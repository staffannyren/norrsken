/**
 * `Dictionary<TKey, TValue>.KeyCollection` / `.ValueCollection` (spec 011
 * FR-012): live read-only views over any keyed source, so `Dictionary` and the
 * 011h dictionaries share them. This module imports no dictionary class.
 */
import { closeCollectionClass } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyInto } from "./copy-to.js";
import { elementEquals } from "./default-comparer.js";
import { throwArgumentNull } from "./throw-helpers.js";
let KeyCollection$rt;
let ValueCollection$rt;
function sourceTypeArgument(source, index) {
    if (source === undefined) {
        return undefined;
    }
    const descriptor = source.constructor
        ?.$runtimeType;
    const collection = descriptor?.kind === "collection" ? descriptor.collection : "Dictionary";
    const slot = source[`$typeArguments$${collection}`] ?? source.$typeArguments$Dictionary;
    return slot?.[index];
}
export class KeyCollection {
    constructor(source) {
        if (source === null || source === undefined) {
            throwArgumentNull("dictionary");
        }
        Object.defineProperty(this, "_source", { value: source });
    }
    static get $runtimeType() {
        KeyCollection$rt ??= {
            kind: "collection",
            collection: "KeyCollection",
            name: "Dictionary`2+KeyCollection",
            fullName: "System.Collections.Generic.Dictionary`2+KeyCollection",
            namespace: "System.Collections.Generic",
            ctor: KeyCollection,
            typeArguments: [],
            variance: ["invariant"],
            interfaces: [
                { collection: "ICollection", arguments: [0] },
                { collection: "IReadOnlyCollection", arguments: [0] },
            ],
            test: (value) => value instanceof KeyCollection,
            closeFor: (instance) => {
                const element = sourceTypeArgument(instance._source, 0);
                return element !== undefined
                    ? closeCollectionClass(KeyCollection.$runtimeType, [element])
                    : KeyCollection.$runtimeType;
            },
        };
        return KeyCollection$rt;
    }
    get count() {
        return this._source.count;
    }
    contains(key) {
        return this._source.containsKey(key);
    }
    copyTo(array, arrayIndex) {
        copyInto(this.toArray(), array, arrayIndex ?? 0);
    }
    toArray() {
        return Array.from(this);
    }
    toJSON() {
        return this.toArray();
    }
    toString() {
        return (this._source.viewTypeName?.("KeyCollection") ??
            collectionTypeName("System.Collections.Generic.Dictionary`2+KeyCollection", ["TKey", "TValue"], this._source.$typeArguments$Dictionary));
    }
    [Symbol.iterator]() {
        return new ProjectionIterator(this._source[Symbol.iterator](), 0);
    }
}
export class ValueCollection {
    constructor(source) {
        if (source === null || source === undefined) {
            throwArgumentNull("dictionary");
        }
        Object.defineProperty(this, "_source", { value: source });
    }
    static get $runtimeType() {
        ValueCollection$rt ??= {
            kind: "collection",
            collection: "ValueCollection",
            name: "Dictionary`2+ValueCollection",
            fullName: "System.Collections.Generic.Dictionary`2+ValueCollection",
            namespace: "System.Collections.Generic",
            ctor: ValueCollection,
            typeArguments: [],
            variance: ["invariant"],
            interfaces: [
                { collection: "ICollection", arguments: [0] },
                { collection: "IReadOnlyCollection", arguments: [0] },
            ],
            test: (value) => value instanceof ValueCollection,
            closeFor: (instance) => {
                const element = sourceTypeArgument(instance._source, 1);
                return element !== undefined
                    ? closeCollectionClass(ValueCollection.$runtimeType, [element])
                    : ValueCollection.$runtimeType;
            },
        };
        return ValueCollection$rt;
    }
    get count() {
        return this._source.count;
    }
    contains(value) {
        for (const item of this) {
            if (elementEquals(item, value)) {
                return true;
            }
        }
        return false;
    }
    copyTo(array, arrayIndex) {
        copyInto(this.toArray(), array, arrayIndex ?? 0);
    }
    toArray() {
        return Array.from(this);
    }
    toJSON() {
        return this.toArray();
    }
    toString() {
        return (this._source.viewTypeName?.("ValueCollection") ??
            collectionTypeName("System.Collections.Generic.Dictionary`2+ValueCollection", ["TKey", "TValue"], this._source.$typeArguments$Dictionary));
    }
    [Symbol.iterator]() {
        return new ProjectionIterator(this._source[Symbol.iterator](), 1);
    }
}
/** One element of each `[key, value]` pair; the source iterator applies the version rule. */
class ProjectionIterator {
    _entries;
    _position;
    constructor(entries, position) {
        this._entries = entries;
        this._position = position;
    }
    next() {
        const step = this._entries.next();
        return step.done === true
            ? { done: true, value: undefined }
            : { done: false, value: step.value[this._position] };
    }
    [Symbol.iterator]() {
        return this;
    }
}
