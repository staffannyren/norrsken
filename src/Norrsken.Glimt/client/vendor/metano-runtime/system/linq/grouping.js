import { HashCore } from "../collections/hash-core.js";
/**
 * `comparer` as .NET's `Lookup` uses it: a `null` key hashes to 0 without asking the
 * comparer, which may throw on it (`GetHashCode(string value) => value.Length`).
 */
function nullSafe(comparer) {
    return comparer === null || comparer === undefined
        ? comparer
        : {
            equals: (a, b) => comparer.equals(a, b),
            getHashCode: (key) => key === null || key === undefined ? 0 : comparer.getHashCode(key),
        };
}
/** Elements of `source` bucketed by `keySelector`; a `null` key is skipped when `skipNullKeys`. */
export function bucketsOf(source, keySelector, comparer, elementSelector, skipNullKeys = false) {
    const buckets = new HashCore(nullSafe(comparer));
    if (elementSelector === undefined && !skipNullKeys && comparer) {
        return bucketAll(source, keySelector, buckets);
    }
    for (const item of source) {
        const key = keySelector(item);
        if (skipNullKeys && (key === null || key === undefined)) {
            continue;
        }
        buckets.append(key, elementSelector === undefined ? item : elementSelector(item));
    }
    return buckets;
}
function bucketAll(source, keySelector, buckets) {
    for (const item of source) {
        buckets.append(keySelector(item), item);
    }
    return buckets;
}
/** The groupings of `buckets`: an iterable bucket that also reads `.key`. */
export function* groupingsOf(buckets) {
    for (const [key, items] of buckets) {
        // `Grouping` is `Iterable<T> & { key }`: the bucket array itself carries the key, so
        // consumers can `for…of` the grouping and read `.key`.
        yield Object.assign(items, { key });
    }
}
