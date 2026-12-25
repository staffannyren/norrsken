let memo;
/** `T?`: the descriptor of the inner type or `null`. Memoized, so `nullableType(x) === nullableType(x)`. */
export function nullableType(inner) {
    memo ??= new WeakMap();
    const known = memo.get(inner);
    if (known !== undefined) {
        return known;
    }
    const created = {
        kind: "nullable",
        name: `Nullable<${inner.name}>`,
        fullName: `System.Nullable<${inner.fullName}>`,
        namespace: "System",
        inner: () => inner,
        test: (value) => value === null || inner.test(value),
    };
    memo.set(inner, created);
    return created;
}
