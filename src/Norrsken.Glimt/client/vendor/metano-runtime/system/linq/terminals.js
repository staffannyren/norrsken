/**
 * Terminal factories — each returns a tagged descriptor whose `apply`
 * walks the source and produces a concrete value (array, scalar,
 * boolean). Same descriptor shape as composition operators so an
 * IQueryable provider can switch over the terminal kind exhaustively
 * (e.g. translate `count` to `SELECT COUNT(*)`, `sum` to
 * `SELECT SUM(<selector>)`, etc.).
 *
 * Short-circuit terminals (`first`, `any`, `contains`) stop iterating
 * as soon as the answer is known.
 */
import { elementEquals } from "../collections/default-comparer.js";
import { Dictionary } from "../collections/dictionary.js";
import { HashSet } from "../collections/hash-set.js";
import { throwArgumentNull, throwOOR } from "../collections/throw-helpers.js";
import { List } from "../collections/list.js";
import { ArgumentOutOfRangeException } from "../exceptions/argument-out-of-range-exception.js";
import { InvalidOperationException } from "../exceptions/invalid-operation-exception.js";
import { compareKeys } from "./compare-keys.js";
import { bucketsOf } from "./grouping.js";
import { Lookup } from "./lookup.js";
export function toArray() {
    return {
        kind: "toArray",
        apply: (source) => [...source],
    };
}
export function toMap(keySelector, valueSelector = ((item) => item), keyQueryable, valueQueryable) {
    return {
        kind: "toMap",
        keySelector,
        valueSelector,
        keyQueryable,
        valueQueryable,
        apply: (source) => {
            const m = new Map();
            for (const item of source)
                m.set(keySelector(item), valueSelector(item));
            return m;
        },
    };
}
export function toSet() {
    return {
        kind: "toSet",
        apply: (source) => new HashSet(source),
    };
}
/** `ToList()`: a new runtime `List` holding the elements in order (spec 011 § LINQ terminals). */
export function toList(typeArguments) {
    return {
        kind: "toList",
        apply: (source) => List.of([...source], typeArguments),
    };
}
export function toDictionary(keySelector, valueSelector, keyQueryable, valueQueryable, typeArguments) {
    const selectValue = valueSelector ?? ((item) => item);
    function materialize(source) {
        const dictionary = new Dictionary(null, null, typeArguments);
        for (const item of source) {
            dictionary.add(keySelector(item), selectValue(item));
        }
        return dictionary;
    }
    return {
        kind: "toDictionary",
        keySelector,
        valueSelector: selectValue,
        keyQueryable,
        valueQueryable,
        apply: materialize,
    };
}
/** `ToHashSet()`: a new runtime `HashSet`; duplicates collapse. */
export function toHashSet(typeArguments) {
    return {
        kind: "toHashSet",
        apply: (source) => HashSet.from(source, null, typeArguments),
    };
}
export function first(predicate, queryable) {
    return {
        kind: "first",
        predicate,
        queryable,
        apply: (source) => {
            for (const item of source)
                if (!predicate || predicate(item))
                    return item;
            throw noElementException(predicate != null);
        },
    };
}
export function firstOrDefault(predicate, defaultValue = null, queryable) {
    return {
        kind: "firstOrDefault",
        predicate,
        defaultValue,
        queryable,
        apply: (source) => {
            for (const item of source)
                if (!predicate || predicate(item))
                    return item;
            return defaultValue;
        },
    };
}
/**
 * `ElementAt(index)`.
 *
 * @throws ArgumentOutOfRangeException when `index` is negative or past the last element.
 */
export function elementAt(index) {
    return {
        kind: "elementAt",
        index,
        apply: (source) => {
            const found = elementOf(source, index);
            if (found === undefined)
                return throwIndexOutOfRange(source);
            return found.value;
        },
    };
}
export function elementAtOrDefault(index, defaultValue = null) {
    return {
        kind: "elementAtOrDefault",
        index,
        defaultValue,
        apply: (source) => {
            const found = elementOf(source, index);
            return found === undefined ? defaultValue : found.value;
        },
    };
}
/**
 * An index outside the source. An array or a `List` (`IList<T>` in .NET) reports the
 * collection message, any other sequence the generic one.
 */
function throwIndexOutOfRange(source) {
    if (Array.isArray(source) || source instanceof List) {
        return throwOOR();
    }
    throw new ArgumentOutOfRangeException("index");
}
/** The element at `index`, boxed so an element that is `undefined` or `null` is told from a miss. */
function elementOf(source, index) {
    if (index < 0)
        return undefined;
    let position = 0;
    for (const item of source) {
        if (position === index)
            return { value: item };
        position++;
    }
    return undefined;
}
export function last(predicate, queryable) {
    return {
        kind: "last",
        predicate,
        queryable,
        apply: (source) => {
            let result;
            let found = false;
            for (const item of source)
                if (!predicate || predicate(item)) {
                    result = item;
                    found = true;
                }
            if (!found)
                throw noElementException(predicate != null);
            return result;
        },
    };
}
export function lastOrDefault(predicate, defaultValue = null, queryable) {
    return {
        kind: "lastOrDefault",
        predicate,
        defaultValue,
        queryable,
        apply: (source) => {
            let result = defaultValue;
            for (const item of source)
                if (!predicate || predicate(item))
                    result = item;
            return result;
        },
    };
}
export function singleOrDefault(predicate, defaultValue = null, queryable) {
    return {
        kind: "singleOrDefault",
        predicate,
        defaultValue,
        queryable,
        apply: (source) => {
            let result = defaultValue;
            let count = 0;
            for (const item of source)
                if (!predicate || predicate(item)) {
                    result = item;
                    if (++count > 1)
                        throw moreThanOneElementException(predicate != null);
                }
            return result;
        },
    };
}
export function single(predicate, queryable) {
    return {
        kind: "single",
        predicate,
        queryable,
        apply: (source) => {
            let result;
            let count = 0;
            for (const item of source)
                if (!predicate || predicate(item)) {
                    result = item;
                    if (++count > 1)
                        throw moreThanOneElementException(predicate != null);
                }
            if (count === 0)
                throw noElementException(predicate != null);
            return result;
        },
    };
}
export function any(predicate, queryable) {
    return {
        kind: "any",
        predicate,
        queryable,
        apply: (source) => {
            for (const item of source)
                if (!predicate || predicate(item))
                    return true;
            return false;
        },
    };
}
export function all(predicate, queryable) {
    return {
        kind: "all",
        predicate,
        queryable,
        apply: (source) => {
            for (const item of source)
                if (!predicate(item))
                    return false;
            return true;
        },
    };
}
export function count(predicate, queryable) {
    return {
        kind: "count",
        predicate,
        queryable,
        apply: (source) => {
            let n = 0;
            for (const item of source)
                if (!predicate || predicate(item))
                    n++;
            return n;
        },
    };
}
/**
 * `Sum()` / `Sum(selector)` over `int`, `double`, … and their nullable forms: nulls count as
 * zero, an empty sequence is `0`. The `decimal` and 64-bit sums are `sumDecimal` and `sumInt64`.
 */
export function sum(selector, queryable) {
    return {
        kind: "sum",
        selector,
        queryable,
        apply: (source) => {
            let total = 0;
            for (const item of source)
                total += (selector ? selector(item) : item) ?? 0;
            return total;
        },
    };
}
/**
 * `Min()` / `Min(selector)` over a sequence of non-nullable values: numbers, strings, `decimal`s,
 * dates, anything ordered. Nulls are skipped; a `NaN` wins, as in .NET.
 *
 * @throws InvalidOperationException for an empty sequence.
 */
export function min(selector, queryable) {
    return {
        kind: "min",
        selector,
        queryable,
        apply: (source) => requireValue(smallest(valuesOf(source, selector))),
    };
}
/**
 * `Min()` / `Min(selector)` over `int?`, `string`, a class, …: nulls are skipped and
 * `null` is the result when no value is left.
 */
export function minNullable(selector, queryable) {
    return {
        kind: "min",
        selector,
        queryable,
        apply: (source) => (smallest(valuesOf(source, selector)) ?? null),
    };
}
/**
 * `Max()` / `Max(selector)` over a sequence of non-nullable values. Nulls are skipped; a `NaN`
 * loses to any other value, as in .NET.
 *
 * @throws InvalidOperationException for an empty sequence.
 */
export function max(selector, queryable) {
    return {
        kind: "max",
        selector,
        queryable,
        apply: (source) => requireValue(largest(valuesOf(source, selector))),
    };
}
/** `Max()` / `Max(selector)` over `int?`, `string`, a class, …: `null` when no value is left. */
export function maxNullable(selector, queryable) {
    return {
        kind: "max",
        selector,
        queryable,
        apply: (source) => (largest(valuesOf(source, selector)) ?? null),
    };
}
/**
 * `MinBy(keySelector)` over a value-typed element: the first element with the smallest key.
 * A `null` key is skipped; when every key is null the first element is the result.
 *
 * @throws InvalidOperationException for an empty sequence.
 */
export function minBy(keySelector, queryable) {
    return {
        kind: "minBy",
        keySelector,
        queryable,
        apply: (source) => requireValue(extremeBy(source, keySelector, -1)),
    };
}
/** `MinBy(keySelector)` over a reference or nullable element: `null` for an empty sequence. */
export function minByNullable(keySelector, queryable) {
    return {
        kind: "minBy",
        keySelector,
        queryable,
        apply: (source) => extremeBy(source, keySelector, -1) ?? null,
    };
}
/**
 * `MaxBy(keySelector)` over a value-typed element: the first element with the largest key.
 *
 * @throws InvalidOperationException for an empty sequence.
 */
export function maxBy(keySelector, queryable) {
    return {
        kind: "maxBy",
        keySelector,
        queryable,
        apply: (source) => requireValue(extremeBy(source, keySelector, 1)),
    };
}
/** `MaxBy(keySelector)` over a reference or nullable element: `null` for an empty sequence. */
export function maxByNullable(keySelector, queryable) {
    return {
        kind: "maxBy",
        keySelector,
        queryable,
        apply: (source) => extremeBy(source, keySelector, 1) ?? null,
    };
}
/**
 * `Average()` / `Average(selector)` over `int`, `double`, …: the sum as a `number`, divided by
 * the count. The `decimal` and 64-bit averages are `averageDecimal` and `averageInt64`.
 *
 * @throws InvalidOperationException for an empty sequence.
 */
export function average(selector, queryable) {
    return {
        kind: "average",
        selector,
        queryable,
        apply: (source) => requireValue(averageOf(valuesOf(source, selector))),
    };
}
/** `Average()` / `Average(selector)` over `int?`, `double?`, …: nulls skipped; `null` when none is left. */
export function averageNullable(selector, queryable) {
    return {
        kind: "average",
        selector,
        queryable,
        apply: (source) => averageOf(valuesOf(source, selector)),
    };
}
/**
 * `Contains(value[, comparer])`: whether an element equals `value` by `comparer`, or, without
 * one, by .NET's `EqualityComparer<T>.Default` (a record, `NaN` and a decimal by value).
 */
export function contains(value, comparer) {
    return {
        kind: "contains",
        value,
        comparer,
        apply: (source) => {
            // A primitive other than NaN is equal to exactly what `===` says, with no comparer. `null`
            // is left out: generated code can hold `undefined` where C# has null.
            if (!comparer && value != null && typeof value !== "object" && !Number.isNaN(value)) {
                for (const element of source)
                    if (element === value)
                        return true;
                return false;
            }
            for (const element of source)
                if (equalsBy(comparer, element, value))
                    return true;
            return false;
        },
    };
}
/**
 * `SequenceEqual(second[, comparer])`: whether both sequences have the same length and equal
 * elements in order, equal by `comparer` or by `EqualityComparer<T>.Default`.
 */
export function sequenceEqual(second, comparer) {
    return {
        kind: "sequenceEqual",
        second,
        comparer,
        apply: (source) => {
            if (second === null || second === undefined)
                throwArgumentNull("second");
            const first = source[Symbol.iterator]();
            const other = second[Symbol.iterator]();
            try {
                while (true) {
                    const a = first.next();
                    const b = other.next();
                    if (a.done || b.done)
                        return a.done === b.done;
                    if (!equalsBy(comparer, a.value, b.value))
                        return false;
                }
            }
            finally {
                first.return?.();
                other.return?.();
            }
        },
    };
}
/**
 * `ToLookup(keySelector[, elementSelector][, comparer])`: a `Lookup` of the elements by key.
 * The second argument is the `elementSelector` function or, in the `(keySelector, comparer)`
 * overload, the comparer object.
 */
export function toLookup(keySelector, elementSelector, comparer) {
    const selectsElement = typeof elementSelector === "function";
    const keyComparer = selectsElement ? comparer : (elementSelector ?? comparer);
    const select = selectsElement ? elementSelector : undefined;
    return {
        kind: "toLookup",
        keySelector,
        elementSelector: select,
        comparer: keyComparer,
        apply: (source) => new Lookup(bucketsOf(source, keySelector, keyComparer, select)),
    };
}
/** `comparer.Equals(a, b)`, or `EqualityComparer<T>.Default` without a comparer. */
function equalsBy(comparer, a, b) {
    return comparer ? comparer.equals(a, b) : elementEquals(a, b);
}
export function aggregate(seed, accumulator) {
    return {
        kind: "aggregate",
        seed,
        accumulator,
        apply: (source) => {
            let result = seed;
            for (const item of source)
                result = accumulator(result, item);
            return result;
        },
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
/** `value` for a sequence that had one, .NET's exception for one that had none. */
function requireValue(value) {
    if (value === undefined || value === null)
        throw new InvalidOperationException(NO_ELEMENTS_MESSAGE);
    return value;
}
/**
 * The smallest of `values`; `undefined` when there are none. `double.NaN` wins over every other
 * value wherever it stands, as in `Enumerable.Min`; `-0` and `0` keep the first one met.
 */
function smallest(values) {
    let result;
    for (const value of values) {
        if (isNaNValue(value))
            return value;
        if (result === undefined || compareKeys(value, result) < 0)
            result = value;
    }
    return result;
}
/**
 * The largest of `values`; `undefined` when there are none. `double.NaN` is the result only
 * when it is all there is, as in `Enumerable.Max`.
 */
function largest(values) {
    let result;
    for (const value of values) {
        if (result === undefined || isNaNValue(result) || compareKeys(value, result) > 0) {
            result = value;
        }
    }
    return result;
}
function isNaNValue(value) {
    return typeof value === "number" && Number.isNaN(value);
}
/**
 * The element of `source` with the smallest (`direction` -1) or largest (1) key, the first one
 * on a tie, as `MinBy` / `MaxBy` pick it. A `null` key is skipped; the first element stands in
 * when every key is null. `undefined` for an empty sequence.
 */
function extremeBy(source, keySelector, direction) {
    let first;
    let hasFirst = false;
    let result;
    let resultKey;
    let hasResult = false;
    for (const item of source) {
        if (!hasFirst) {
            first = item;
            hasFirst = true;
        }
        const key = keySelector(item);
        if (key == null)
            continue;
        if (!hasResult || compareKeys(key, resultKey) * direction > 0) {
            result = item;
            resultKey = key;
            hasResult = true;
        }
    }
    return hasResult ? result : first;
}
/** The sum as a `number` divided by the count of `values`; `null` when there are none. */
function averageOf(values) {
    let total = 0;
    let count = 0;
    for (const value of values) {
        total += value;
        count++;
    }
    return count === 0 ? null : total / count;
}
/** .NET's message for `Average`, `Min`, `Max`, `MinBy` and `MaxBy` over an empty sequence. */
const NO_ELEMENTS_MESSAGE = "Sequence contains no elements";
/** .NET's exception for a sequence with no element, or with none that matches its predicate. */
function noElementException(hasPredicate) {
    return new InvalidOperationException(hasPredicate ? "Sequence contains no matching element" : "Sequence contains no elements");
}
/** .NET's exception for a sequence with more than one element (that matches its predicate). */
function moreThanOneElementException(hasPredicate) {
    return new InvalidOperationException(hasPredicate
        ? "Sequence contains more than one matching element"
        : "Sequence contains more than one element");
}
