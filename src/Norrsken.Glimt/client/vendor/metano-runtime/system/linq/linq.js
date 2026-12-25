export function linq(source, ...ops) {
    const start = typeof source === "string" ? codeUnitsOf(source) : source;
    const result = ops.reduce((acc, op) => op.apply(acc), start);
    // Attach the original stage list to the materialized result so an
    // IQueryable-style consumer can introspect the chain. Skipped for
    // primitive results (terminals like `count` / `sum` return numbers
    // / booleans where defineProperty would throw).
    if (result !== null && typeof result === "object") {
        try {
            Object.defineProperty(result, LINQ_STAGES, {
                value: ops,
                enumerable: false,
                configurable: true,
            });
        }
        catch {
            // Frozen objects (e.g. a consumer's pre-frozen Iterable) silently
            // fall through; introspection will not be available but the
            // closure path still works.
        }
    }
    return result;
}
/**
 * Symbol-keyed slot the runtime attaches to every object-typed result
 * of {@link linq} so an introspecting consumer (IQueryable provider,
 * query planner, debugger) can read the descriptor chain without
 * reaching for closures or hand-rolling a capture helper. Scoped via
 * `Symbol.for` so multiple module copies (e.g. duplicate npm
 * resolutions) share the slot.
 */
export const LINQ_STAGES = Symbol.for("metano-runtime/system/linq:stages");
/**
 * Reads the descriptor chain attached by {@link linq} on a query
 * result. Returns `undefined` when the value is a primitive, was
 * produced outside this runtime, or had introspection suppressed.
 */
export function getStages(query) {
    if (query === null || typeof query !== "object")
        return undefined;
    const value = query[LINQ_STAGES];
    return Array.isArray(value) ? value : undefined;
}
export function stages(...ops) {
    return ops;
}
/* eslint-enable @typescript-eslint/no-explicit-any */
/**
 * The UTF-16 code units of `text`, read lazily: a C# string enumerates them,
 * where a JS string's own iterator yields code points, so a surrogate pair
 * would be one element (#695). No array is built, so an early-exit operator
 * (`first`, `any`, `take`) reads only the units it needs.
 */
function codeUnitsOf(text) {
    return {
        [Symbol.iterator]: () => {
            let index = 0;
            return {
                next: () => index < text.length
                    ? { done: false, value: text[index++] }
                    : { done: true, value: undefined },
            };
        },
    };
}
