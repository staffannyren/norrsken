import { cannotConvertTo, contractNameOf } from "./contract-name.js";
import { JsonException, NotSupportedException } from "./errors.js";
import { JsonNonIntegerNumber, JsonNumberText } from "./exact-json-number.js";
const dispatchIndexes = new WeakMap();
function dispatchIndexOf(polymorphism) {
    const cached = dispatchIndexes.get(polymorphism);
    if (cached) {
        return cached;
    }
    const index = buildDispatchIndex(polymorphism);
    dispatchIndexes.set(polymorphism, index);
    return index;
}
function buildDispatchIndex(polymorphism) {
    const variants = polymorphism.derived.map((entry) => ({
        tag: entry.tag,
        spec: entry.spec(),
        test: entry.test,
        abstract: entry.abstract,
    }));
    const byConstructor = new Map();
    const byTag = new Map();
    for (const variant of variants) {
        if (variant.spec.type) {
            byConstructor.set(variant.spec.type, { spec: variant.spec, tag: variant.tag });
        }
        if (variant.tag !== undefined) {
            byTag.set(variant.tag, variant);
        }
    }
    const testOrder = polymorphism.testOrder ?? variants.map((_, position) => position);
    const structural = testOrder
        .map((position) => variants[position])
        .filter((variant) => variant?.test !== undefined);
    return { byConstructor, byTag, structural };
}
// ─── Serialize ───────────────────────────────────────────────────────────────
/**
 * Chooses the contract and tag a polymorphic base writes `value` with
 * (FR-005, FR-019): a class instance by its constructor (a registered type
 * first, then the base itself), a plain object by the `[PlainObject]` variant
 * guards in test order, anything else by `unknownDerivedType`.
 */
export function resolveSerializeTarget(value, spec, polymorphism) {
    const index = dispatchIndexOf(polymorphism);
    const target = isPlainObject(value)
        ? matchStructuralVariant(value, spec, polymorphism, index)
        : matchConstructor(constructorOf(value), spec, index);
    return target ?? unknownDerivedTypeTarget(value, spec, polymorphism, index);
}
/** A value whose prototype is `Object.prototype` or `null`: it has no runtime type. */
function isPlainObject(value) {
    if (typeof value !== "object" || value === null) {
        return false;
    }
    const prototype = Object.getPrototypeOf(value);
    return prototype === Object.prototype || prototype === null;
}
function constructorOf(value) {
    return Object.getPrototypeOf(value).constructor;
}
function matchConstructor(runtimeType, spec, index) {
    const registered = index.byConstructor.get(runtimeType);
    if (registered) {
        return registered;
    }
    return runtimeType === spec.type ? { spec } : undefined;
}
/**
 * The first `[PlainObject]` variant whose guard accepts `value`. With none,
 * a concrete `[PlainObject]` base writes the value as itself, with no tag,
 * when its own guard (`baseTest`) accepts it (FR-019 rule 5); otherwise the
 * value is an unregistered runtime type.
 */
function matchStructuralVariant(value, spec, polymorphism, index) {
    const variant = index.structural.find((candidate) => candidate.test(value));
    if (variant) {
        return variant;
    }
    return polymorphism.baseTest?.(value) ? { spec } : undefined;
}
/**
 * The target of a runtime type the base does not register (FR-005), per
 * `unknownDerivedType`: fail, the base contract with no tag, or the nearest
 * registered ancestor (else the base contract).
 */
function unknownDerivedTypeTarget(value, spec, polymorphism, index) {
    switch (polymorphism.unknownDerivedType ?? "failSerialization") {
        case "failSerialization":
            throw new NotSupportedException(`Runtime type '${runtimeTypeNameOf(value)}' is not supported by polymorphic type ` +
                `'${contractNameOf(spec)}'.`);
        case "fallBackToBaseType":
            return { spec };
        case "fallBackToNearestAncestor":
            return nearestRegisteredAncestorOf(value, index) ?? { spec };
    }
}
/**
 * The registration of the nearest ancestor class of `value`'s constructor,
 * abstract registrations included (FR-017). A plain object has none: its
 * most specific matching guard already is its nearest ancestor (FR-019).
 */
function nearestRegisteredAncestorOf(value, index) {
    if (isPlainObject(value)) {
        return undefined;
    }
    for (const ancestor of ancestorConstructorsOf(constructorOf(value))) {
        const registered = index.byConstructor.get(ancestor);
        if (registered) {
            return registered;
        }
    }
    return undefined;
}
/** The constructors `runtimeType` extends, nearest first. */
function* ancestorConstructorsOf(runtimeType) {
    const parent = Object.getPrototypeOf(runtimeType);
    if (parent === null || parent === Function.prototype) {
        return;
    }
    yield parent;
    yield* ancestorConstructorsOf(parent);
}
/** The runtime type name STJ would report: the constructor's name, `Object` for a plain object. */
function runtimeTypeNameOf(value) {
    if (isPlainObject(value)) {
        return "Object";
    }
    const runtimeType = constructorOf(value);
    return runtimeType?.name || "Object";
}
// ─── Deserialize ─────────────────────────────────────────────────────────────
/** The prefix System.Text.Json reserves for metadata property names. */
const METADATA_PREFIX = "$";
/** The metadata property of a preserved array. */
const VALUES_KEY = "$values";
/** Metadata names System.Text.Json knows besides the discriminator, unsupported here. */
const REFERENCE_METADATA_NAMES = new Set(["$id", "$ref"]);
/** A metadata property that is unsupported, or not the first key of the payload. */
const NOT_FIRST_METADATA_MESSAGE = "The metadata property is either not supported by the type or is not the first property in " +
    "the deserialized JSON object.";
/** Any other key that starts with `$` in a polymorphic payload. */
const DOLLAR_PROPERTY_MESSAGE = "Properties that start with '$' are not allowed in types that support metadata. Either " +
    "replace the character or disable reference preservation and polymorphic deserialization.";
/** `$values` as the first key of a polymorphic payload. */
const LEADING_VALUES_MESSAGE = "A '$values' metadata property must always be preceded by other metadata properties, such " +
    "as '$id' or '$type'.";
const ARRAY_INDEX_PATTERN = /^(?:0|[1-9]\d*)$/;
const MAX_ARRAY_INDEX = 4_294_967_294;
const INT32_MIN = -2_147_483_648;
const INT32_MAX = 2_147_483_647;
/**
 * Chooses the contract a polymorphic base reads `raw` with (FR-007): the
 * contract of a known tag, the base for a missing tag (or an ignored unknown
 * one) of a concrete base. Throws System.Text.Json's exceptions otherwise,
 * including for misplaced metadata: a later discriminator, `$id` / `$ref` /
 * `$values`, or any other `$`-prefixed key.
 */
export function resolveDeserializeTarget(raw, spec, polymorphism) {
    if (!hasTaggedRegistration(polymorphism)) {
        return contractOfUntaggedHierarchy(spec, polymorphism);
    }
    const keys = documentOrderKeysOf(raw);
    const allowsOutOfOrderTag = spec.readOptions?.allowOutOfOrderMetadataProperties ?? false;
    return allowsOutOfOrderTag
        ? resolveWithTagAnywhere(raw, keys, spec, polymorphism)
        : resolveWithLeadingTag(raw, keys, spec, polymorphism);
}
/** Whether any registration declares a tag: without one, nothing is read as metadata. */
export function hasTaggedRegistration(polymorphism) {
    return dispatchIndexOf(polymorphism).byTag.size > 0;
}
/**
 * A hierarchy whose registrations are all untagged reads like a
 * non-polymorphic contract (measured on .NET 10): a concrete base reads its
 * own contract, `$`-prefixed keys included, and an abstract or interface
 * base cannot be read.
 */
function contractOfUntaggedHierarchy(spec, polymorphism) {
    if (polymorphism.abstract) {
        throw notSupportedAbstractTypeException(spec);
    }
    return spec;
}
/**
 * The default: the tag counts only as the first key. Metadata in the first
 * position is checked before a missing tag is reported; every later key is
 * checked after the contract is chosen.
 */
function resolveWithLeadingTag(raw, keys, spec, polymorphism) {
    const { discriminator } = polymorphism;
    const [firstKey] = keys;
    const hasLeadingTag = firstKey === discriminator;
    if (!hasLeadingTag && firstKey !== undefined) {
        throwIfLeadingMetadata(firstKey);
    }
    const tag = hasLeadingTag ? readTag(raw[discriminator], spec) : undefined;
    const registration = registrationOf(tag, polymorphism);
    const laterKeys = hasLeadingTag ? keys.slice(1) : keys;
    // An abstract registration fails only after the metadata that directly
    // follows its tag has been read (DECIDED-12).
    if (registration?.abstract) {
        throwIfMetadataFollowsTag(laterKeys[0]);
    }
    const target = contractOfTag(tag, registration, spec, polymorphism);
    for (const key of laterKeys) {
        throwIfMetadata(key, discriminator, NOT_FIRST_METADATA_MESSAGE);
    }
    return target;
}
/**
 * `allowOutOfOrderMetadataProperties`: every key is checked in document
 * order (the tag's JSON kind where it appears), and the contract is chosen
 * after the walk. A `$values` key makes System.Text.Json expect a preserved
 * array: a data key before it, or any non-metadata key after it, fails with
 * its two-reason message; an object that ends with `$values` pending fails
 * after its tag is resolved, or with the leading-`$values` message when it
 * has no tag (measured on .NET 10).
 */
function resolveWithTagAnywhere(raw, keys, spec, polymorphism) {
    const walk = { tag: undefined, sawDataKey: false, valuesPending: false };
    for (const key of keys) {
        visitOutOfOrderKey(key, raw, spec, polymorphism.discriminator, walk);
    }
    if (!walk.valuesPending) {
        return contractOfTag(walk.tag, registrationOf(walk.tag, polymorphism), spec, polymorphism);
    }
    if (walk.tag === undefined) {
        throw new JsonException(LEADING_VALUES_MESSAGE);
    }
    throwIfUnrecognizedTag(walk.tag, polymorphism);
    throw new JsonException(NOT_FIRST_METADATA_MESSAGE);
}
function visitOutOfOrderKey(key, raw, spec, discriminator, walk) {
    if (key === discriminator) {
        walk.tag = readTag(raw[discriminator], spec);
        return;
    }
    if (isReferenceMetadataKey(key)) {
        throw new JsonException(NOT_FIRST_METADATA_MESSAGE);
    }
    if (key === VALUES_KEY) {
        if (walk.sawDataKey) {
            throw new JsonException(outOfOrderValuesMessage(key, spec));
        }
        walk.valuesPending = true;
        return;
    }
    if (walk.valuesPending) {
        throw new JsonException(outOfOrderValuesMessage(key, spec));
    }
    throwIfMetadata(key, discriminator, NOT_FIRST_METADATA_MESSAGE);
    walk.sawDataKey = true;
}
/**
 * STJ's two-reason message when `$values` and a non-metadata `propertyName`
 * share an object read with out-of-order metadata allowed.
 */
function outOfOrderValuesMessage(propertyName, spec) {
    return ("Deserialization failed for one of these reasons:\n" +
        "1. A JSON object containing metadata for a nested array includes a non-metadata property " +
        `'${propertyName}'.\n` +
        `2. The JSON value could not be converted to ${contractNameOf(spec)}.`);
}
/**
 * The keys of a parsed object in JSON document order, as far as JS keeps it:
 * array-index keys (`"0"`, `"1"`, …) are enumerated first whatever their
 * position, so they are left out. They never start with `$`, so the metadata
 * checks lose nothing; only an index key written before the tag goes
 * unnoticed (a documented divergence).
 */
function documentOrderKeysOf(raw) {
    return Object.keys(raw).filter((key) => !isArrayIndex(key));
}
function isArrayIndex(key) {
    return ARRAY_INDEX_PATTERN.test(key) && Number(key) <= MAX_ARRAY_INDEX;
}
/** `$id` / `$ref`: reference-preservation metadata, which a polymorphic read never accepts. */
function isReferenceMetadataKey(key) {
    return REFERENCE_METADATA_NAMES.has(key);
}
/** The registration `tag` selects; `undefined` for a missing or an unknown tag. */
function registrationOf(tag, polymorphism) {
    return tag === undefined ? undefined : dispatchIndexOf(polymorphism).byTag.get(tag);
}
/**
 * `$id` / `$ref` / `$values` right after the tag fail as misplaced metadata
 * before an abstract registration is reported (measured on .NET 10).
 */
function throwIfMetadataFollowsTag(key) {
    if (key !== undefined && (key === VALUES_KEY || isReferenceMetadataKey(key))) {
        throw new JsonException(NOT_FIRST_METADATA_MESSAGE);
    }
}
/** `$id` / `$ref` / `$values` as the first key fail before a missing tag is reported. */
function throwIfLeadingMetadata(key) {
    if (key === VALUES_KEY) {
        throw new JsonException(LEADING_VALUES_MESSAGE);
    }
    if (isReferenceMetadataKey(key)) {
        throw new JsonException(NOT_FIRST_METADATA_MESSAGE);
    }
}
/**
 * Rejects a key System.Text.Json reads as misplaced metadata: the
 * discriminator, `$id` / `$ref` (unsupported or not first), `$values` (with
 * `valuesMessage`), or any other key that starts with `$`.
 */
function throwIfMetadata(key, discriminator, valuesMessage) {
    const message = metadataErrorMessageOf(key, discriminator, valuesMessage);
    if (message !== undefined) {
        throw new JsonException(message);
    }
}
function metadataErrorMessageOf(key, discriminator, valuesMessage) {
    if (key === discriminator || isReferenceMetadataKey(key)) {
        return NOT_FIRST_METADATA_MESSAGE;
    }
    if (key === VALUES_KEY) {
        return valuesMessage;
    }
    return key.startsWith(METADATA_PREFIX) ? DOLLAR_PROPERTY_MESSAGE : undefined;
}
/**
 * The contract a tag selects (FR-007), given the tag's `registration`
 * (`registrationOf`); `undefined` is a missing tag. An unknown tag reads
 * like a missing one under `ignoreUnrecognizedTags`.
 */
function contractOfTag(tag, registration, spec, polymorphism) {
    if (tag === undefined) {
        return contractWithoutTag(spec, polymorphism);
    }
    if (registration) {
        return contractOfRegistration(registration);
    }
    throwIfUnrecognizedTag(tag, polymorphism);
    return contractWithoutTag(spec, polymorphism);
}
/**
 * The contract a known tag reads (the base's own for a self-registration).
 * An abstract registration cannot be read (DECIDED-12, measured on .NET 10):
 * an abstract type that is itself polymorphic reports its missing tag, as
 * its own read dispatches again; any other abstract type is unsupported.
 */
function contractOfRegistration(registration) {
    const { spec } = registration;
    if (!registration.abstract) {
        return spec;
    }
    if (spec.polymorphism) {
        throw missingDiscriminatorException(spec);
    }
    throw notSupportedAbstractTypeException(spec);
}
/**
 * Rejects a tag no derived type registers, unless `ignoreUnrecognizedTags`
 * lets it through. Only the tag itself is checked: an object that ends with
 * `$values` pending fails as misplaced metadata even on an abstract base
 * (measured on .NET 10), so the missing-tag rule must not run there.
 */
function throwIfUnrecognizedTag(tag, polymorphism) {
    const isRegistered = dispatchIndexOf(polymorphism).byTag.has(tag);
    if (isRegistered || polymorphism.ignoreUnrecognizedTags) {
        return;
    }
    throw new JsonException(`Read unrecognized type discriminator id '${tag}'.`);
}
/**
 * A missing tag reads the base contract of a concrete base; an abstract or
 * interface base cannot be read.
 */
function contractWithoutTag(spec, polymorphism) {
    if (polymorphism.abstract) {
        throw missingDiscriminatorException(spec);
    }
    return spec;
}
/**
 * System.Text.Json's error for a polymorphic abstract or interface `spec`
 * read without a tag it can use.
 */
function missingDiscriminatorException(spec) {
    return new NotSupportedException(`The JSON payload for polymorphic interface or abstract type '${contractNameOf(spec)}' ` +
        "must specify a type discriminator.");
}
/**
 * System.Text.Json's error for reading an abstract or interface `spec` that
 * no tag dispatches away from: an abstract registration, or the base of a
 * hierarchy without tags.
 */
function notSupportedAbstractTypeException(spec) {
    return new NotSupportedException("Deserialization of interface or abstract types is not supported. " +
        `Type '${contractNameOf(spec)}'.`);
}
/**
 * A tag is a JSON string or a JSON number that fits an `Int32`, which
 * System.Text.Json reads it as; any other number (a `JsonNumberText` or
 * `JsonNonIntegerNumber` leaf of an exact tree included: `1.0` and `1e0`
 * are not integer tokens) cannot be converted to the base, and any other
 * JSON value is not a valid metadata property.
 */
function readTag(value, spec) {
    if (typeof value === "string") {
        return value;
    }
    if (value instanceof JsonNumberText || value instanceof JsonNonIntegerNumber) {
        throw cannotConvertTo(spec);
    }
    if (typeof value !== "number") {
        throw new JsonException("The '$id', '$ref' or '$type' metadata properties must be JSON strings. " +
            `Current token type is '${tokenTypeOf(value)}'.`);
    }
    if (!isInt32(value)) {
        throw cannotConvertTo(spec);
    }
    return value;
}
function isInt32(value) {
    return Number.isInteger(value) && value >= INT32_MIN && value <= INT32_MAX;
}
/** The `JsonTokenType` name System.Text.Json reports for a non-scalar parsed value. */
function tokenTypeOf(value) {
    if (value === null) {
        return "Null";
    }
    if (typeof value === "boolean") {
        return value ? "True" : "False";
    }
    return Array.isArray(value) ? "StartArray" : "StartObject";
}
