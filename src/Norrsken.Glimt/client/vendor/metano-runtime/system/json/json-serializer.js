import { serializeWithSpec, deserializeWithSpec, serializeWithValueSpec, deserializeWithValueSpec, } from "./spec-plans.js";
import { specNumberTextLeaves } from "./exact-number-reads.js";
import { mayHoldNumberTextLeaf, parseJsonText, readJsonText } from "./json-text-reader.js";
import { readNull } from "./null-reads.js";
import { isValueSpec } from "./spec-kind.js";
import { writeJsonText } from "./json-text-writer.js";
import { throwIfNull } from "../argument-guards.js";
/**
 * Serializes through either spec kind: an object contract walks its
 * properties, and writes a `null` value as JSON `null` (FR-037); a value root
 * converts through its descriptor exactly as a property of that type would
 * (custom converters still match by kind).
 */
function serializeWithInfo(value, spec, converters) {
    if (isValueSpec(spec)) {
        return serializeWithValueSpec(value, spec, converters);
    }
    // `undefined` (an absent optional member) writes `null` too, as a `ref`
    // property does: C# has only `null`, and JSON has no `undefined`.
    if (value == null) {
        return null;
    }
    return serializeWithSpec(value, spec, converters);
}
/**
 * Reads through either spec kind. JSON `null` at the root reads as `null`,
 * or throws `JsonException` for a value type (`readNull`, FR-037). Only
 * `null` is checked: `JSON.parse` never yields `undefined`.
 */
function deserializeWithInfo(data, spec, converters, treeNumbers) {
    if (data === null) {
        return readNull(spec);
    }
    if (isValueSpec(spec)) {
        return deserializeWithValueSpec(data, spec, converters, treeNumbers);
    }
    return deserializeWithSpec(data, spec, converters, treeNumbers);
}
/**
 * Reads JSON text as System.Text.Json's `Deserialize(string)` does (#457).
 * The path is chosen per spec, once: a spec whose closure reads no number
 * from its exact text (no `decimal`, no `long` / `ulong`) reads
 * `JSON.parse(text)`, as before. One that does reads the exact tree
 * (`readJsonText`), so each `decimal` is built from its source digits and
 * each 64-bit integer from its source token (spec 012 FR-053), unless the
 * text can hold no number the tree would keep as text
 * (`mayHoldNumberTextLeaf`), when `JSON.parse` builds the same tree. Invalid
 * text throws STJ's `JsonException` on every path.
 */
function deserializeTextWithInfo(text, spec, converters) {
    throwIfNull(text, "json");
    throwIfNull(spec, "jsonTypeInfo");
    const leaves = specNumberTextLeaves(spec);
    const readsExactTree = leaves !== undefined && mayHoldNumberTextLeaf(text, leaves);
    if (readsExactTree) {
        return deserializeWithInfo(readJsonText(text, leaves), spec, converters, "exact");
    }
    return deserializeWithInfo(parseJsonText(text), spec, converters);
}
/**
 * Writes JSON text as System.Text.Json's `Serialize(value, JsonTypeInfo<T>)`
 * does (#741): the tree `serialize` builds, written by `writeJsonText`
 * (STJ's escaping and number text, not `JSON.stringify`'s), laid out as the spec's
 * `writeOptions` say (`WriteIndented` and friends, #752).
 */
function serializeTextWithInfo(value, spec, converters) {
    throwIfNull(spec, "jsonTypeInfo");
    return writeJsonText(serializeWithInfo(value, spec, converters), spec.writeOptions);
}
/**
 * A bound serializer that uses a SerializerContext to resolve custom converters
 * and look up specs by constructor.
 */
export class BoundSerializer {
    context;
    constructor(context) {
        this.context = context;
    }
    serialize(value, spec) {
        return serializeWithInfo(value, spec, this.context.converters);
    }
    /** Serialize a value to JSON text, as System.Text.Json writes it. */
    serializeText(value, spec) {
        return serializeTextWithInfo(value, spec, this.context.converters);
    }
    deserialize(data, spec) {
        return deserializeWithInfo(data, spec, this.context.converters);
    }
    deserializeText(text, spec) {
        return deserializeTextWithInfo(text, spec, this.context.converters);
    }
    /** Resolve a spec by constructor — throws if not registered. */
    specFor(type) {
        const spec = this.context.resolve(type);
        if (!spec) {
            throw new Error(`No TypeSpec registered for ${type.name}. ` +
                `Make sure the type is listed in [JsonSerializable] on the context.`);
        }
        return spec;
    }
}
/**
 * Static serializer — mirrors the C# `JsonSerializer` API.
 *
 * Usage:
 * ```ts
 * // Direct with spec
 * const json = JsonSerializer.serialize(order, JsonContext.default.order);
 * const order = JsonSerializer.deserializeText(text, JsonContext.default.order); // Order | null
 * const fromTree = JsonSerializer.deserialize(JSON.parse(text), JsonContext.default.order);
 *
 * // With context (for custom converters + spec lookup)
 * const s = JsonSerializer.withContext(JsonContext.default);
 * const json = s.serialize(order, s.specFor(Order));
 * ```
 */
export class JsonSerializer {
    constructor() { }
    static serialize(value, spec, converters) {
        return serializeWithInfo(value, spec, converters);
    }
    /**
     * Serialize a value to JSON text using the given spec, as System.Text.Json's
     * `Serialize(value, JsonTypeInfo<T>)` writes it: no whitespace, strings
     * escaped by its default encoder (`<` is `\u003C`, `é` is `\u00E9`),
     * numbers in .NET's round-trip text (`1E+20`), `decimal` and 64-bit
     * integers with their exact digits, `null` as `null`. NaN and the
     * infinities throw `ArgumentException`, as STJ throws for them.
     */
    static serializeText(value, spec, converters) {
        return serializeTextWithInfo(value, spec, converters);
    }
    static deserialize(data, spec, converters) {
        return deserializeWithInfo(data, spec, converters);
    }
    static deserializeText(text, spec, converters) {
        return deserializeTextWithInfo(text, spec, converters);
    }
    /** Create a bound serializer that uses the context's converters and registry. */
    static withContext(context) {
        return new BoundSerializer(context);
    }
}
