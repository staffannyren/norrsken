export class RedBlackTree {
    compare;
    root;
    count;
    constructor(compare) {
        this.compare = compare;
        this.root = null;
        this.count = 0;
    }
    /** The node whose key compares equal to `key`, or `null`. */
    find(key) {
        let node = this.root;
        while (node !== null) {
            const order = this.compare(key, node.key);
            if (order === 0) {
                return node;
            }
            node = order < 0 ? node.left : node.right;
        }
        return null;
    }
    /**
     * Inserts `key` with `value` and returns the new node, or returns the
     * existing node of an equal key unchanged (the caller decides whether to
     * overwrite its value).
     */
    insert(key, value) {
        let parent = null;
        let order = 0;
        let node = this.root;
        while (node !== null) {
            order = this.compare(key, node.key);
            if (order === 0) {
                return { node, inserted: false };
            }
            parent = node;
            node = order < 0 ? node.left : node.right;
        }
        const created = { key, value, left: null, right: null, parent, red: true };
        if (parent === null) {
            this.root = created;
        }
        else if (order < 0) {
            parent.left = created;
        }
        else {
            parent.right = created;
        }
        this.count++;
        this.fixAfterInsertion(created);
        return { node: created, inserted: true };
    }
    /** Removes the node of `key`; `false` when no key compares equal. */
    delete(key) {
        const node = this.find(key);
        if (node === null) {
            return false;
        }
        this.deleteNode(node);
        return true;
    }
    /** Removes `node`, which must belong to this tree. */
    deleteNode(node) {
        this.count--;
        let target = node;
        if (target.left !== null && target.right !== null) {
            const next = minimumOf(target.right);
            target.key = next.key;
            target.value = next.value;
            target = next;
        }
        const replacement = target.left ?? target.right;
        if (replacement !== null) {
            this.replace(target, replacement);
            target.left = target.right = target.parent = null;
            if (!target.red) {
                this.fixAfterDeletion(replacement);
            }
            return;
        }
        if (target.parent === null) {
            this.root = null;
            return;
        }
        if (!target.red) {
            this.fixAfterDeletion(target);
        }
        this.detach(target);
    }
    clear() {
        this.root = null;
        this.count = 0;
    }
    /** The smallest node, or `null` when empty. */
    first() {
        return this.root === null ? null : minimumOf(this.root);
    }
    /** The largest node, or `null` when empty. */
    last() {
        return this.root === null ? null : maximumOf(this.root);
    }
    /** The smallest node whose key is greater than or equal to `key`, or `null`. */
    ceiling(key) {
        let node = this.root;
        let best = null;
        while (node !== null) {
            const order = this.compare(key, node.key);
            if (order === 0) {
                return node;
            }
            if (order < 0) {
                best = node;
                node = node.left;
            }
            else {
                node = node.right;
            }
        }
        return best;
    }
    /** The largest node whose key is less than or equal to `key`, or `null`. */
    floor(key) {
        let node = this.root;
        let best = null;
        while (node !== null) {
            const order = this.compare(key, node.key);
            if (order === 0) {
                return node;
            }
            if (order > 0) {
                best = node;
                node = node.right;
            }
            else {
                node = node.left;
            }
        }
        return best;
    }
    replace(target, replacement) {
        const parent = target.parent;
        replacement.parent = parent;
        if (parent === null) {
            this.root = replacement;
        }
        else if (target === parent.left) {
            parent.left = replacement;
        }
        else {
            parent.right = replacement;
        }
    }
    detach(target) {
        const parent = target.parent;
        if (parent !== null) {
            if (target === parent.left) {
                parent.left = null;
            }
            else {
                parent.right = null;
            }
            target.parent = null;
        }
    }
    rotateLeft(node) {
        const pivot = node.right;
        if (pivot === null) {
            return;
        }
        node.right = pivot.left;
        if (pivot.left !== null) {
            pivot.left.parent = node;
        }
        this.replace(node, pivot);
        pivot.left = node;
        node.parent = pivot;
    }
    rotateRight(node) {
        const pivot = node.left;
        if (pivot === null) {
            return;
        }
        node.left = pivot.right;
        if (pivot.right !== null) {
            pivot.right.parent = node;
        }
        this.replace(node, pivot);
        pivot.right = node;
        node.parent = pivot;
    }
    fixAfterInsertion(inserted) {
        let node = inserted;
        while (node !== null && node !== this.root && isRed(node.parent)) {
            const parent = node.parent;
            const grandparent = parentOf(parent);
            if (parent === leftOf(grandparent)) {
                const uncle = rightOf(grandparent);
                if (isRed(uncle)) {
                    setBlack(parent);
                    setBlack(uncle);
                    setRed(grandparent);
                    node = grandparent;
                    continue;
                }
                if (node === rightOf(parent)) {
                    node = parent;
                    this.rotateLeftOf(node);
                }
                setBlack(parentOf(node));
                setRed(parentOf(parentOf(node)));
                this.rotateRightOf(parentOf(parentOf(node)));
                continue;
            }
            const uncle = leftOf(grandparent);
            if (isRed(uncle)) {
                setBlack(parent);
                setBlack(uncle);
                setRed(grandparent);
                node = grandparent;
                continue;
            }
            if (node === leftOf(parent)) {
                node = parent;
                this.rotateRightOf(node);
            }
            setBlack(parentOf(node));
            setRed(parentOf(parentOf(node)));
            this.rotateLeftOf(parentOf(parentOf(node)));
        }
        setBlack(this.root);
    }
    fixAfterDeletion(start) {
        let node = start;
        while (node !== null && node !== this.root && !isRed(node)) {
            if (node === leftOf(parentOf(node))) {
                let sibling = rightOf(parentOf(node));
                if (isRed(sibling)) {
                    setBlack(sibling);
                    setRed(parentOf(node));
                    this.rotateLeftOf(parentOf(node));
                    sibling = rightOf(parentOf(node));
                }
                if (!isRed(leftOf(sibling)) && !isRed(rightOf(sibling))) {
                    setRed(sibling);
                    node = parentOf(node);
                    continue;
                }
                if (!isRed(rightOf(sibling))) {
                    setBlack(leftOf(sibling));
                    setRed(sibling);
                    this.rotateRightOf(sibling);
                    sibling = rightOf(parentOf(node));
                }
                setColor(sibling, isRed(parentOf(node)));
                setBlack(parentOf(node));
                setBlack(rightOf(sibling));
                this.rotateLeftOf(parentOf(node));
                node = this.root;
                continue;
            }
            let sibling = leftOf(parentOf(node));
            if (isRed(sibling)) {
                setBlack(sibling);
                setRed(parentOf(node));
                this.rotateRightOf(parentOf(node));
                sibling = leftOf(parentOf(node));
            }
            if (!isRed(rightOf(sibling)) && !isRed(leftOf(sibling))) {
                setRed(sibling);
                node = parentOf(node);
                continue;
            }
            if (!isRed(leftOf(sibling))) {
                setBlack(rightOf(sibling));
                setRed(sibling);
                this.rotateLeftOf(sibling);
                sibling = leftOf(parentOf(node));
            }
            setColor(sibling, isRed(parentOf(node)));
            setBlack(parentOf(node));
            setBlack(leftOf(sibling));
            this.rotateRightOf(parentOf(node));
            node = this.root;
        }
        setBlack(node);
    }
    rotateLeftOf(node) {
        if (node !== null) {
            this.rotateLeft(node);
        }
    }
    rotateRightOf(node) {
        if (node !== null) {
            this.rotateRight(node);
        }
    }
}
/** The in-order successor of `node`, or `null` after the largest node. */
export function successor(node) {
    if (node.right !== null) {
        return minimumOf(node.right);
    }
    let child = node;
    let parent = node.parent;
    while (parent !== null && child === parent.right) {
        child = parent;
        parent = parent.parent;
    }
    return parent;
}
/** The in-order predecessor of `node`, or `null` before the smallest node. */
export function predecessor(node) {
    if (node.left !== null) {
        return maximumOf(node.left);
    }
    let child = node;
    let parent = node.parent;
    while (parent !== null && child === parent.left) {
        child = parent;
        parent = parent.parent;
    }
    return parent;
}
function minimumOf(start) {
    let node = start;
    while (node.left !== null) {
        node = node.left;
    }
    return node;
}
function maximumOf(start) {
    let node = start;
    while (node.right !== null) {
        node = node.right;
    }
    return node;
}
// Null-safe accessors: a missing node is a black leaf, as in the textbook algorithm.
function isRed(node) {
    return node?.red === true;
}
function parentOf(node) {
    return node === null ? null : node.parent;
}
function leftOf(node) {
    return node === null ? null : node.left;
}
function rightOf(node) {
    return node === null ? null : node.right;
}
function setColor(node, red) {
    if (node !== null) {
        node.red = red;
    }
}
function setRed(node) {
    setColor(node, true);
}
function setBlack(node) {
    setColor(node, false);
}
