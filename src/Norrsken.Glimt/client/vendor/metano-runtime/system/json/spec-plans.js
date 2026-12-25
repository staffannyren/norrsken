// Only the contract walks (the hot path: one container per object) open and
// close containers with enter/exit; the collection converters keep the
// closure-based `readContainer` / `writeContainer` (#456).
import { enterReadContainer, enterWriteContainer, exitContainer } from "./container-depth.js";
import { cannotConvertTo, contractNameOf } from "./contract-name.js";
import { valueTypeNameOf } from "./null-reads.js";
import { createConverterSetCache } from "./converter-set-cache.js";
import { JsonException } from "./errors.js";
import { numberOfTreeValue } from "./exact-json-number.js";
import { hasTaggedRegistration, resolveDeserializeTarget, resolveSerializeTarget, } from "./polymorphism.js";
import { propertyLookupPlanOf } from "./property-lookup.js";
import { resolveConverter } from "./converters.js";
// ─── Core serialize/deserialize by spec ──────────────────────────────────────
/**
 * Collects all properties from a spec chain, walking the base hierarchy.
 * Base properties come first, own properties last: the declaration order a
 * factory reads, **not** the wire order (see `collectWireProperties`). An
 * override appears once per spec that declares it.
 */
export function collectProperties(spec) {
    const base = spec.base ? collectProperties(spec.base) : [];
    return [...base, ...spec.properties];
}
/**
 * The properties a spec writes and reads, in System.Text.Json's wire order
 * (FR-009): the spec's own properties, then its base's, recursively. A JSON
 * name appears once, from its most-derived declaration, and a base
 * declaration whose `ts` name a more-derived spec lists in
 * `ignoredProperties` (a `[JsonIgnore]` override) is left out. When any
 * property has an `order` (`[JsonPropertyOrder]`), the list is then sorted by
 * it, stably, across the whole chain (measured: `{"Der2":20,"Base3":3,"Der1":10,
 * "Base1":1,"Der3":30,"Base2":2}` for orders -5, -5, 0, 0, 1, 5).
 */
export function collectWireProperties(spec) {
    const wire = [];
    const writtenNames = new Set();
    const ignoredNames = new Set();
    for (const contract of specChainOf(spec)) {
        const visible = contract.properties.filter((property) => !ignoredNames.has(property.ts) && !writtenNames.has(property.json));
        for (const property of visible) {
            writtenNames.add(property.json);
            wire.push(property);
        }
        for (const name of contract.ignoredProperties ?? []) {
            ignoredNames.add(name);
        }
    }
    return wire.some(hasExplicitOrder) ? wire.sort(byPropertyOrder) : wire;
}
function hasExplicitOrder(property) {
    return property.order !== undefined;
}
function byPropertyOrder(left, right) {
    return (left.order ?? 0) - (right.order ?? 0);
}
/** The spec and its bases, most-derived first. */
function* specChainOf(spec) {
    yield spec;
    if (spec.base) {
        yield* specChainOf(spec.base);
    }
}
/**
 * The plans of every custom-converter set, per kind of tree numbers. A plan
 * holds converters resolved against its set, so the set is part of the key:
 * plans are cached per spec inside each set's entry
 * (`converter-set-cache.ts`). Only `deserializeText` reads exact trees, so
 * the `exact` plans exist only for the specs it reads that way.
 */
const specPlansByTreeNumbers = {
    parsed: /* @__PURE__ */ createConverterSetCache((converters) => createSpecPlans(converters, "parsed")),
    exact: /* @__PURE__ */ createConverterSetCache((converters) => createSpecPlans(converters, "exact")),
};
function specPlansFor(customConverters, treeNumbers = "parsed") {
    return specPlansByTreeNumbers[treeNumbers].entryFor(customConverters);
}
function createSpecPlans(customConverters, treeNumbers) {
    const specPlans = new WeakMap();
    const valueConverters = new WeakMap();
    const plans = {
        customConverters,
        treeNumbers,
        planOf: (spec) => cachedIn(specPlans, spec, () => compileSpecPlan(spec, plans)),
        valueConverterOf: (spec) => cachedIn(valueConverters, spec, () => resolveConverter(spec.descriptor, plans, spec.readOptions)),
    };
    return plans;
}
/**
 * How a property's conversion error names the declaring contract, as
 * System.Text.Json does (#485): `{"At":"03:04:60"}` on a `HolderTimeOnly`
 * names `HolderTimeOnly`, while a value root or an element names the
 * temporal type itself.
 */
function contractErrorNameOf(spec) {
    return () => contractNameOf(spec);
}
/**
 * Compiles `spec` without calling into it: nested specs and derived
 * contracts are resolved when a value first reaches them, so the plan of a
 * recursive spec never compiles itself.
 *
 * Every property's converter is resolved here, on the spec's first use, so a
 * malformed descriptor (a hand-written spec error) fails then, even when the
 * value lacks that property.
 */
function compileSpecPlan(spec, plans) {
    const properties = collectWireProperties(spec);
    const assignedIfPresent = new Set(spec.assignIfPresent);
    const propertyPlans = properties.map((property) => ({
        property,
        converter: resolveConverter(property.type, plans, spec.readOptions, contractErrorNameOf(spec)),
        assignIfPresent: assignedIfPresent.has(property.ts),
    }));
    const writeContract = contractWriterOf(propertyPlans);
    const readContract = contractReaderOf(spec, propertyPlans);
    const { polymorphism } = spec;
    if (!polymorphism) {
        return {
            serialize: (value) => writeContract(value),
            deserialize: (data) => readContract(requireJsonObject(data, spec)),
            writeContract,
            readContract,
        };
    }
    return {
        serialize: (value) => serializePolymorphic(value, spec, polymorphism, plans),
        deserialize: (data) => deserializePolymorphic(data, spec, polymorphism, plans),
        writeContract,
        readContract,
    };
}
/**
 * Serialize a TS object to a JSON-safe plain object using the given spec. A
 * polymorphic spec first chooses the derived contract and writes its tag
 * before every property (FR-005); the chosen contract is never dispatched
 * again (FR-006).
 */
export function serializeWithSpec(value, spec, customConverters) {
    return specPlansFor(customConverters).planOf(spec).serialize(value);
}
function serializePolymorphic(value, spec, polymorphism, plans) {
    const target = resolveSerializeTarget(value, spec, polymorphism);
    const typeMetadata = target.tag === undefined ? undefined : { name: polymorphism.discriminator, tag: target.tag };
    return plans.planOf(target.spec).writeContract(value, typeMetadata);
}
/** Writes a value with exactly the given properties, after the tag when one is given. */
function contractWriterOf(propertyPlans) {
    const writeProperties = propertyWriterOf(propertyPlans);
    return (value, typeMetadata) => {
        enterWriteContainer();
        try {
            const result = {};
            if (typeMetadata) {
                result[typeMetadata.name] = typeMetadata.tag;
            }
            writeProperties(value, result);
            return result;
        }
        finally {
            exitContainer();
        }
    };
}
/** Writes every property of `source` into `result`, in wire order. */
function propertyWriterOf(propertyPlans) {
    return (source, result) => {
        for (const { property, converter } of propertyPlans) {
            const tsValue = source[property.ts];
            if (tsValue == null && property.omitWhenNull) {
                continue;
            }
            if (tsValue == null && property.optional) {
                result[property.json] = null;
                continue;
            }
            result[property.json] = converter.serialize(tsValue);
        }
    };
}
/**
 * Deserialize unknown data (from JSON.parse) into a typed instance using the
 * spec. A polymorphic spec reads the derived contract its tag selects
 * (FR-007). `treeNumbers` says how `data` holds its numbers; a root number
 * leaf reads as the number it is, which no contract accepts.
 */
export function deserializeWithSpec(data, spec, customConverters, treeNumbers = "parsed") {
    const plan = specPlansFor(customConverters, treeNumbers).planOf(spec);
    const root = treeNumbers === "exact" ? numberOfTreeValue(data) : data;
    // The plan reads `spec` or one of its registered derived contracts, so it builds a `T`.
    return plan.deserialize(root);
}
function deserializePolymorphic(data, spec, polymorphism, plans) {
    const raw = requireJsonObject(data, spec);
    const target = resolveDeserializeTarget(raw, spec, polymorphism);
    const metadataKey = consumedMetadataKeyOf(polymorphism);
    return plans.planOf(target).readContract(raw, metadataKey);
}
/**
 * The discriminator a polymorphic read consumes as metadata, never as a
 * property; none for a hierarchy without tags, which reads like a
 * non-polymorphic contract.
 */
function consumedMetadataKeyOf(polymorphism) {
    return hasTaggedRegistration(polymorphism) ? polymorphism.discriminator : undefined;
}
/** `data` as a JSON object; any other JSON value cannot be converted to the contract. */
function requireJsonObject(data, spec) {
    if (data === null || typeof data !== "object" || Array.isArray(data)) {
        throw cannotConvertTo(spec);
    }
    return data;
}
/**
 * Reads a JSON object with exactly the given properties of `spec` and builds
 * it with `spec`'s factory, under `spec`'s read options.
 */
function contractReaderOf(spec, propertyPlans) {
    const properties = propertyPlans.map(({ property }) => property);
    const lookupPlan = propertyLookupPlanOf(properties, spec.readOptions);
    const readProperties = propertyReaderOf(spec, propertyPlans);
    const assignPresentMembers = presentMemberAssignerOf(propertyPlans);
    return (raw, metadataKey) => {
        enterReadContainer("object");
        try {
            const deserialized = readProperties(lookupPlan(raw, metadataKey));
            return assignPresentMembers(spec.factory(deserialized), deserialized);
        }
        finally {
            exitContainer();
        }
    };
}
/**
 * Sets every member of the contract's `assignIfPresent` list the payload
 * carried on the constructed value, in wire order (System.Text.Json follows
 * the payload's order; the order only shows through setter side effects).
 */
function presentMemberAssignerOf(propertyPlans) {
    const names = propertyPlans
        .filter(({ assignIfPresent }) => assignIfPresent)
        .map(({ property }) => property.ts);
    if (names.length === 0) {
        return (value) => value;
    }
    return (value, deserialized) => {
        const target = value;
        for (const name of names) {
            if (name in deserialized) {
                target[name] = deserialized[name];
            }
        }
        return value;
    };
}
/**
 * Reads every property through `jsonValueOf` into the factory's input. An
 * absent (missing or `null`) optional property reads as `null`; a missing
 * required one throws; a missing one of the contract's `assignIfPresent`
 * list is left out; a `null` on a non-nullable value-type property throws
 * naming the declaring contract, as System.Text.Json does (#471).
 */
function propertyReaderOf(spec, propertyPlans) {
    return (jsonValueOf) => {
        const deserialized = {};
        for (const { property, converter, assignIfPresent } of propertyPlans) {
            const jsonValue = jsonValueOf(property);
            if (jsonValue === undefined && assignIfPresent) {
                continue;
            }
            const isAbsent = jsonValue == null;
            if (isAbsent && property.optional) {
                deserialized[property.ts] = null;
                continue;
            }
            if (jsonValue === null &&
                !property.optional &&
                valueTypeNameOf(property.type) !== undefined) {
                throw cannotConvertTo(spec);
            }
            if (jsonValue === undefined) {
                throw new JsonException(`Missing required property: "${property.json}"`);
            }
            deserialized[property.ts] = converter.deserialize(jsonValue);
        }
        return deserialized;
    };
}
// ─── Value specs ─────────────────────────────────────────────────────────────
/**
 * Serializes a non-object root through its descriptor, exactly as a property
 * of that type would be (custom converters still match by kind).
 */
export function serializeWithValueSpec(value, spec, customConverters) {
    return specPlansFor(customConverters).valueConverterOf(spec).serialize(value);
}
/**
 * Deserializes a non-object root through its descriptor, under the spec's
 * read options. `treeNumbers` says how `data` holds its numbers.
 */
export function deserializeWithValueSpec(data, spec, customConverters, treeNumbers = "parsed") {
    return specPlansFor(customConverters, treeNumbers).valueConverterOf(spec).deserialize(data);
}
// ─── Memoization ─────────────────────────────────────────────────────────────
function cachedIn(cache, key, build) {
    const cached = cache.get(key);
    if (cached !== undefined) {
        return cached;
    }
    const built = build();
    cache.set(key, built);
    return built;
}
