/**
 * `create` builds the entry of a sequence on first use; it receives its own
 * copy of the sequence, which later changes to the caller's array never reach.
 */
export function createConverterSetCache(create) {
    const root = newNode();
    return {
        entryFor(converters) {
            const sequence = converters ?? [];
            const node = sequence.reduce(childOf, root);
            return (node.entry ??= create(sequence.slice()));
        },
    };
}
function newNode() {
    return { next: new WeakMap() };
}
function childOf(node, converter) {
    const child = node.next.get(converter);
    if (child) {
        return child;
    }
    const created = newNode();
    node.next.set(converter, created);
    return created;
}
