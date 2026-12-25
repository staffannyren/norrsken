/**
 * JSON numbers with their exact digits, as System.Text.Json reads and writes
 * a `decimal` (and, once it maps to `bigint`, a `long`, #450), instead of the
 * double a JS `number` rounds them to.
 *
 * On write, the leaf is a `JSON.rawJSON(text)` object, which `JSON.stringify`
 * writes as the text itself, unquoted (measured on Node 24.11 and Bun
 * 1.4.2). An engine without `JSON.rawJSON` writes the approximate double
 * instead, the behavior before #458. TypeScript's lib does not declare either
 * function yet, hence the local types.
 *
 * On read (#457), `JsonSerializer.deserializeText` keeps a number with more
 * significant digits than a double holds as a `JsonNumberText` leaf — and,
 * for a spec that reads a `long` / `ulong`, marks every other number with a
 * fraction or an exponent as a `JsonNonIntegerNumber` — which the converters
 * that read exact numbers take as they are and every other converter reads
 * as the `number` `JSON.parse` gives.
 */
import { lazyValue } from "../lazy-value.js";
/** This engine's `JSON.rawJSON` / `JSON.isRawJSON`, detected once, on first use. */
const engineJson = /* @__PURE__ */ lazyValue(() => {
    const json = JSON;
    return {
        rawJson: typeof json.rawJSON === "function" ? json.rawJSON : undefined,
        isRawJson: typeof json.isRawJSON === "function" ? json.isRawJSON : undefined,
    };
});
/**
 * The writer for an engine whose `JSON.rawJSON` is `rawJson`: the raw JSON
 * leaf when it exists, `approximate()` otherwise.
 */
export function exactNumberWriterOf(rawJson) {
    if (rawJson === undefined) {
        return (_text, approximate) => approximate();
    }
    return (text) => rawJson(text);
}
const engineWriter = /* @__PURE__ */ lazyValue(() => exactNumberWriterOf(engineJson().rawJson));
/** The writer of this engine. */
export const writeExactNumber = (text, approximate) => engineWriter()(text, approximate);
/**
 * The text of a `JSON.rawJSON` leaf, so the tree `serialize` returns can be
 * passed to `deserialize` without a `JSON.stringify` / `JSON.parse` trip;
 * `undefined` for any other value.
 */
export function rawJsonTextOf(value) {
    const isLeaf = typeof value === "object" && engineJson().isRawJson?.(value) === true;
    return isLeaf ? value.rawJSON : undefined;
}
/**
 * `value` as the exact JSON number leaf when it is a `bigint`, else the
 * value itself (spec 012 FR-056): a `bigint` that reaches a passthrough
 * converter — an `object` slot, a branded value — must not reach
 * `JSON.stringify`, which throws on one (R4). An engine without
 * `JSON.rawJSON` writes the approximate double, as `writeExactNumber` does.
 *
 * The check is the value itself, not a walk: a `bigint` nested one level
 * down — inside an `object`-typed member's value — still reaches
 * `JSON.stringify` (FR-056's documented limit; a `[PlainObject]` or record
 * goes through its contract's converters, which convert every property).
 */
export function exactBigIntLeafOf(value) {
    return typeof value === "bigint"
        ? writeExactNumber(value.toString(), () => Number(value))
        : value;
}
/**
 * A JSON number read with more significant digits than a double holds
 * exactly (#457), kept as its source text. Only the trees
 * `JsonSerializer.deserializeText` builds hold one; the converters that do not
 * read exact digits never see it (`numberOfTreeValue`).
 */
export class JsonNumberText {
    text;
    constructor(text) {
        this.text = text;
    }
}
/**
 * A JSON number with a fraction or an exponent and at most 15 significant
 * digits, read by `deserializeText` for a spec that reads a 64-bit integer
 * (spec 012 FR-053). Its double is exact, so only its shape is kept: it is
 * not an integer token, which a `long` / `ulong` and an int tag reject. Every
 * other converter reads `value`, a `decimal` included (#457 reads a number of
 * at most 15 digits from its double). No text is copied, so marking a
 * fraction costs one small object.
 */
export class JsonNonIntegerNumber {
    value;
    constructor(value) {
        this.value = value;
    }
}
/**
 * The exact text of a number leaf: a `JsonNumberText` read from JSON text, or
 * a `JSON.rawJSON` leaf `serialize` wrote; `undefined` for any other value.
 */
export function exactNumberTextOf(value) {
    return value instanceof JsonNumberText ? value.text : rawJsonTextOf(value);
}
/**
 * `value`, with a `JsonNumberText` or `JsonNonIntegerNumber` leaf read as the
 * `number` `JSON.parse` gives.
 */
export function numberOfTreeValue(value) {
    if (value instanceof JsonNonIntegerNumber) {
        return value.value;
    }
    return value instanceof JsonNumberText ? Number(value.text) : value;
}
/**
 * `value` with every number leaf of its subtree read as the `number`
 * `JSON.parse` gives, for a converter that gets a whole subtree: a custom one
 * (a custom `array` or `ref` converter reads the elements and members
 * itself) and every built-in one that is no container or `ref` (an `object`
 * slot, a `[Branded]` factory's input, an enum's error). Copy-on-write: only
 * the arrays and objects that hold a leaf, directly or below, are copied;
 * any other value is returned as is. A spread copy keeps `__proto__` an own
 * property, as `JSON.parse` builds it.
 */
export function treeWithDoubles(value) {
    if (value instanceof JsonNumberText || value instanceof JsonNonIntegerNumber) {
        return numberOfTreeValue(value);
    }
    if (Array.isArray(value)) {
        return arrayWithDoubles(value);
    }
    if (value !== null && typeof value === "object") {
        return objectWithDoubles(value);
    }
    return value;
}
function arrayWithDoubles(array) {
    let copy;
    for (let index = 0; index < array.length; index++) {
        const item = array[index];
        const converted = treeWithDoubles(item);
        if (converted !== item) {
            copy ??= array.slice();
            copy[index] = converted;
        }
    }
    return copy ?? array;
}
function objectWithDoubles(object) {
    let copy;
    for (const [key, item] of Object.entries(object)) {
        const converted = treeWithDoubles(item);
        if (converted !== item) {
            copy ??= { ...object };
            copy[key] = converted;
        }
    }
    return copy ?? object;
}
