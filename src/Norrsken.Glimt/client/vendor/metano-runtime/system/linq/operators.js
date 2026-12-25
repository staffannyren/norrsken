import { HashCore } from "../collections/hash-core.js";
import { HashSet } from "../collections/hash-set.js";
import { compareKeys } from "./compare-keys.js";
import { bucketsOf, groupingsOf } from "./grouping.js";
class OrderedIter {
    source;
    comparers;
    constructor(source, comparers) {
        this.source = source;
        this.comparers = comparers;
    }
    *[Symbol.iterator]() {
        const arr = [...this.source];
        arr.sort((a, b) => {
            for (const cmp of this.comparers) {
                const r = cmp(a, b);
                if (r !== 0)
                    return r;
            }
            return 0;
        });
        yield* arr;
    }
}
function ascendingComparer(keySelector) {
    return (a, b) => compareKeys(keySelector(a), keySelector(b));
}
function descendingComparer(keySelector) {
    return (a, b) => -compareKeys(keySelector(a), keySelector(b));
}
export function where(predicate, queryable) {
    return {
        kind: "where",
        predicate,
        queryable,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let i = 0;
                for (const item of source)
                    if (predicate(item, i++))
                        yield item;
            },
        }),
    };
}
export function select(selector, queryable) {
    return {
        kind: "select",
        selector,
        queryable,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let i = 0;
                for (const item of source)
                    yield selector(item, i++);
            },
        }),
    };
}
export function selectMany(selector, queryable) {
    return {
        kind: "selectMany",
        selector,
        queryable,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let i = 0;
                for (const item of source)
                    for (const inner of selector(item, i++))
                        yield inner;
            },
        }),
    };
}
export function take(count) {
    return {
        kind: "take",
        count,
        apply: (source) => ({
            *[Symbol.iterator]() {
                if (count <= 0)
                    return;
                let n = 0;
                for (const item of source) {
                    yield item;
                    if (++n >= count)
                        return;
                }
            },
        }),
    };
}
export function skip(count) {
    return {
        kind: "skip",
        count,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let n = 0;
                for (const item of source) {
                    if (n++ < count)
                        continue;
                    yield item;
                }
            },
        }),
    };
}
export function takeWhile(predicate, queryable) {
    return {
        kind: "takeWhile",
        predicate,
        queryable,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let i = 0;
                for (const item of source) {
                    if (!predicate(item, i++))
                        return;
                    yield item;
                }
            },
        }),
    };
}
export function skipWhile(predicate, queryable) {
    return {
        kind: "skipWhile",
        predicate,
        queryable,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let i = 0;
                let skipping = true;
                for (const item of source) {
                    if (skipping && predicate(item, i++))
                        continue;
                    skipping = false;
                    yield item;
                }
            },
        }),
    };
}
/** `Distinct()` / `Distinct(comparer)`: the first of each element, equal by the comparer or by value. */
export function distinct(comparer) {
    return {
        kind: "distinct",
        comparer,
        apply: (source) => ({
            *[Symbol.iterator]() {
                const seen = new HashSet(null, comparer);
                for (const item of source)
                    if (!seen.contains(item)) {
                        seen.add(item);
                        yield item;
                    }
            },
        }),
    };
}
export function defaultIfEmpty(defaultValue = null) {
    return {
        kind: "defaultIfEmpty",
        defaultValue,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let any = false;
                for (const item of source) {
                    any = true;
                    yield item;
                }
                if (!any)
                    yield defaultValue;
            },
        }),
    };
}
export function distinctBy(keySelector, queryable) {
    return {
        kind: "distinctBy",
        keySelector,
        queryable,
        apply: (source) => ({
            *[Symbol.iterator]() {
                const seen = new HashSet();
                for (const item of source) {
                    const key = keySelector(item);
                    if (!seen.contains(key)) {
                        seen.add(key);
                        yield item;
                    }
                }
            },
        }),
    };
}
export function concat(other) {
    return {
        kind: "concat",
        other,
        apply: (source) => ({
            *[Symbol.iterator]() {
                for (const item of source)
                    yield item;
                for (const item of other)
                    yield item;
            },
        }),
    };
}
/** `Union(second)`: the distinct elements of the source, then those of `other` it lacks. */
export function union(other) {
    return {
        kind: "union",
        other,
        apply: (source) => ({
            *[Symbol.iterator]() {
                const seen = new HashSet();
                for (const item of source) {
                    if (!seen.contains(item)) {
                        seen.add(item);
                        yield item;
                    }
                }
                for (const item of other) {
                    if (!seen.contains(item)) {
                        seen.add(item);
                        yield item;
                    }
                }
            },
        }),
    };
}
/** `Intersect(second)`: the distinct elements of the source that `other` holds too, in source order. */
export function intersect(other) {
    return {
        kind: "intersect",
        other,
        apply: (source) => ({
            *[Symbol.iterator]() {
                const remaining = new HashSet(other);
                for (const item of source) {
                    if (remaining.remove(item))
                        yield item;
                }
            },
        }),
    };
}
/** `Except(second)`: the distinct elements of the source that `other` lacks, in source order. */
export function except(other) {
    return {
        kind: "except",
        other,
        apply: (source) => ({
            *[Symbol.iterator]() {
                const excluded = new HashSet(other);
                for (const item of source) {
                    if (!excluded.contains(item)) {
                        excluded.add(item);
                        yield item;
                    }
                }
            },
        }),
    };
}
export function append(element) {
    return {
        kind: "append",
        element,
        apply: (source) => ({
            *[Symbol.iterator]() {
                for (const item of source)
                    yield item;
                yield element;
            },
        }),
    };
}
export function prepend(element) {
    return {
        kind: "prepend",
        element,
        apply: (source) => ({
            *[Symbol.iterator]() {
                yield element;
                for (const item of source)
                    yield item;
            },
        }),
    };
}
export function reverse() {
    return {
        kind: "reverse",
        apply: (source) => ({
            *[Symbol.iterator]() {
                const buffer = [...source];
                for (let i = buffer.length - 1; i >= 0; i--)
                    yield buffer[i];
            },
        }),
    };
}
export function orderBy(keySelector, queryable) {
    return {
        kind: "orderBy",
        keySelector,
        queryable,
        apply: (source) => new OrderedIter(source, [ascendingComparer(keySelector)]),
    };
}
export function orderByDescending(keySelector, queryable) {
    return {
        kind: "orderByDescending",
        keySelector,
        queryable,
        apply: (source) => new OrderedIter(source, [descendingComparer(keySelector)]),
    };
}
/**
 * Secondary sort applied after `orderBy` / `orderByDescending`. Reaches
 * back into the upstream `OrderedIter` to extend its comparer list, so
 * the final sort uses every key in declaration order. Calling `thenBy`
 * without a prior orderBy degenerates to a single-key sort by the
 * provided key.
 */
export function thenBy(keySelector, queryable) {
    return {
        kind: "thenBy",
        keySelector,
        queryable,
        apply: (source) => {
            const cmp = ascendingComparer(keySelector);
            return source instanceof OrderedIter
                ? new OrderedIter(source.source, [...source.comparers, cmp])
                : new OrderedIter(source, [cmp]);
        },
    };
}
export function thenByDescending(keySelector, queryable) {
    return {
        kind: "thenByDescending",
        keySelector,
        queryable,
        apply: (source) => {
            const cmp = descendingComparer(keySelector);
            return source instanceof OrderedIter
                ? new OrderedIter(source.source, [...source.comparers, cmp])
                : new OrderedIter(source, [cmp]);
        },
    };
}
/**
 * Groups elements by a key. Yields one <see cref="Grouping{K, T}"/> per
 * distinct key — an Iterable carrying the shared key on `key` plus the
 * items in source order — in the order the keys are first seen. Keys are
 * equal as .NET's `EqualityComparer<K>.Default` (or `comparer`) says. Materializes
 * the source to bucket items but each enumeration of the result re-runs the bucketing.
 */
export function groupBy(keySelector, comparer, queryable) {
    return {
        kind: "groupBy",
        keySelector,
        comparer,
        queryable,
        apply: (source) => ({
            // A generator, so the source is read on the first `next()`, as .NET's GroupBy does. With the
            // default comparison the bucketing runs in this generator body, where V8 keeps it as fast as
            // a native `Map` loop; a user comparer goes through the shared `bucketsOf`.
            *[Symbol.iterator]() {
                if (comparer) {
                    yield* groupingsOf(bucketsOf(source, keySelector, comparer));
                    return;
                }
                const buckets = new HashCore();
                const entries = buckets._entries;
                for (const item of source) {
                    const key = keySelector(item);
                    if (typeof key === "object" && key !== null) {
                        buckets.append(key, item);
                        continue;
                    }
                    const bucket = entries.get(key);
                    if (bucket === undefined) {
                        entries.set(key, [item]);
                    }
                    else {
                        bucket.push(item);
                    }
                }
                yield* groupingsOf(buckets);
            },
        }),
    };
}
/**
 * `Join(inner, outerKeySelector, innerKeySelector, resultSelector[, comparer])`: for each
 * outer element, in order, one result per inner element of an equal key, in inner order.
 * A `null` key matches nothing. The inner source is read once the first outer element is, and an
 * inner with no key ends the join there.
 */
export function join(inner, outerKeySelector, innerKeySelector, resultSelector, comparer) {
    return {
        kind: "join",
        inner,
        outerKeySelector,
        innerKeySelector,
        resultSelector,
        comparer,
        apply: (source) => ({
            *[Symbol.iterator]() {
                let matches;
                for (const outer of source) {
                    if (matches === undefined) {
                        matches = bucketsOf(inner, innerKeySelector, comparer, undefined, true);
                        // .NET reads one outer element, and stops there when the inner has no key.
                        if (matches.size === 0)
                            return;
                    }
                    const key = outerKeySelector(outer);
                    const bucket = key === null || key === undefined ? undefined : matches.get(key);
                    if (bucket !== undefined) {
                        for (const item of bucket)
                            yield resultSelector(outer, item);
                    }
                }
            },
        }),
    };
}
export function zip(other, resultSelector, queryable) {
    return {
        kind: "zip",
        other,
        resultSelector,
        queryable,
        apply: (source) => ({
            *[Symbol.iterator]() {
                const itA = source[Symbol.iterator]();
                const itB = other[Symbol.iterator]();
                try {
                    while (true) {
                        const a = itA.next();
                        const b = itB.next();
                        if (a.done || b.done)
                            return;
                        yield resultSelector(a.value, b.value);
                    }
                }
                finally {
                    itA.return?.();
                    itB.return?.();
                }
            },
        }),
    };
}
