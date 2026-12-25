let memo;
/**
 * A memoized nominal descriptor for concrete types without a descriptor (#711):
 * equal only to itself, never a wildcard, and never matches a runtime value directly.
 */
export function opaqueType(fullName) {
    memo ??= new Map();
    const known = memo.get(fullName);
    if (known !== undefined) {
        return known;
    }
    const lastDot = fullName.lastIndexOf(".");
    const created = {
        kind: "opaque",
        name: lastDot >= 0 ? fullName.slice(lastDot + 1) : fullName,
        fullName,
        namespace: lastDot >= 0 ? fullName.slice(0, lastDot) : "",
        test: (_value) => false,
    };
    memo.set(fullName, created);
    return created;
}
