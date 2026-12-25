/**
 * The LINQ terminals over C#'s `decimal`, which is a decimal.js `Decimal`: `Sum` and `Average`
 * for `decimal` and `decimal?` sources or selectors. They keep the `kind` of the `number`
 * terminals, so an IQueryable provider translates both alike, and .NET's semantics: nulls
 * skipped, `InvalidOperationException` for an empty non-nullable average and `null` for an
 * empty nullable one. Only `metano-runtime/system/decimal`, outside the barrel, imports
 * decimal.js, so a project that never uses `decimal` does not load it: the values are read
 * through the structural {@link DecimalValue}, and the sum takes the `Decimal` class to build
 * its `0`. `Min` and `Max` over decimals are the generic `min` and
 * `max`, which order them through {@link compareKeys}.
 */
import { InvalidOperationException } from "../exceptions/invalid-operation-exception.js";
/**
 * `Sum()` / `Sum(selector)` over `decimal` or `decimal?`: nulls skipped, `0` when empty.
 * `zero` is the `Decimal` class.
 */
export function sumDecimal(zero, selector, queryable) {
    return {
        kind: "sum",
        selector,
        queryable,
        apply: (source) => {
            let total = new zero(0);
            for (const value of valuesOf(source, selector))
                total = total.plus(value);
            return total;
        },
    };
}
export function averageDecimal(selector, queryable) {
    return {
        kind: "average",
        selector,
        queryable,
        apply: (source) => {
            const average = averageOf(valuesOf(source, selector));
            if (average === null)
                throw new InvalidOperationException("Sequence contains no elements");
            return average;
        },
    };
}
export function averageNullableDecimal(selector, queryable) {
    return {
        kind: "average",
        selector,
        queryable,
        apply: (source) => averageOf(valuesOf(source, selector)),
    };
}
/** The non-null values of `source`, through `selector` when there is one. */
function* valuesOf(source, selector) {
    for (const item of source) {
        const value = selector ? selector(item) : item;
        if (value != null)
            yield value;
    }
}
function averageOf(values) {
    let total = null;
    let count = 0;
    for (const value of values) {
        total = total === null ? value : total.plus(value);
        count++;
    }
    return total === null ? null : total.div(count);
}
