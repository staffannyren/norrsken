/** The node for a key tuple under `root`, creating the path on first use. */
export function memoNodeFor(root, keys) {
    return keys.reduce((node, key) => childOf(node, key), root);
}
function childOf(node, key) {
    const children = (node.children ??= new Map());
    const known = children.get(key);
    if (known !== undefined) {
        return known;
    }
    const created = {};
    children.set(key, created);
    return created;
}
