import { NullReferenceException } from "../exceptions/null-reference-exception.js";
import { closeCollectionFor, emptyCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyInto } from "./copy-to.js";
import { elementEquals } from "./default-comparer.js";
import { throwArgumentNull, throwOOR, throwReadOnly } from "./throw-helpers.js";
let ReadOnlyList$rt;
let empty;
/**
 * Mirrors `System.Collections.ObjectModel.ReadOnlyCollection<T>` (spec 011
 * FR-054): its own class (`instanceof List` is `false`, as `is List<T>` in
 * .NET), a live read-only view over an `IList<T>` or a native array. Reads and
 * `count` follow the source, enumeration is the source's own (a `List` source
 * throws on modification, an array does not), and every mutator throws
 * `NotSupportedException` (`Collection is read-only.`).
 */
export class ReadOnlyList {
    /** `new ReadOnlyCollection<T>(list)`: `ArgumentNullException` (`list`) for `null`. */
    constructor(source, typeArguments) {
        if (source === null || source === undefined) {
            throwArgumentNull("list");
        }
        Object.defineProperty(this, "_source", { value: source });
        Object.defineProperty(this, "$typeArguments$ReadOnlyList", {
            value: typeArguments ?? undefined,
        });
    }
    /** `Array.AsReadOnly(array)`: `ArgumentNullException` (`array`) for `null`. */
    static fromArray(array, typeArguments) {
        if (array === null || array === undefined) {
            throwArgumentNull("array");
        }
        return new ReadOnlyList(array, typeArguments);
    }
    /** `ReadOnlyCollection<T>.Empty`: one shared instance, built on first read. */
    static empty(typeArguments) {
        if (typeArguments) {
            return emptyCollectionFor(ReadOnlyList.$runtimeType, typeArguments, () => new ReadOnlyList([], typeArguments));
        }
        empty ??= new ReadOnlyList([]);
        // The one empty instance serves every `T`: it holds no element.
        return empty;
    }
    static get $runtimeType() {
        ReadOnlyList$rt ??= {
            kind: "collection",
            collection: "ReadOnlyList",
            name: "ReadOnlyCollection",
            fullName: "System.Collections.ObjectModel.ReadOnlyCollection",
            namespace: "System.Collections.ObjectModel",
            ctor: ReadOnlyList,
            typeArguments: [],
            variance: ["invariant"],
            interfaces: [
                { collection: "IList", arguments: [0] },
                { collection: "ICollection", arguments: [0] },
                { collection: "IReadOnlyList", arguments: [0] },
                { collection: "IReadOnlyCollection", arguments: [0] },
            ],
            test: (value) => value instanceof ReadOnlyList,
            closeFor: (instance) => closeCollectionFor(ReadOnlyList.$runtimeType, instance),
        };
        return ReadOnlyList$rt;
    }
    get count() {
        const source = this._source;
        return isArraySource(source) ? source.length : source.count;
    }
    get length() {
        return this.count;
    }
    get isReadOnly() {
        return true;
    }
    /** The source's element; an array source is bounds-checked as .NET's array `IList<T>` indexer. */
    get(index) {
        const source = this._source;
        if (!isArraySource(source)) {
            return source.get(index);
        }
        if (index >>> 0 >= source.length) {
            throwOOR();
        }
        // Checked just above: `noUncheckedIndexedAccess` cannot see it.
        return source[index];
    }
    /** `list[^n]`. */
    fromEnd(n) {
        return this.get(this.count - n);
    }
    indexOf(item) {
        const source = this._source;
        if (!isArraySource(source)) {
            return source.indexOf(item);
        }
        return source.findIndex((candidate) => elementEquals(candidate, item));
    }
    contains(item) {
        const source = this._source;
        return isArraySource(source) ? this.indexOf(item) >= 0 : source.contains(item);
    }
    copyTo(array, arrayIndex = 0) {
        const source = this._source;
        if (isArraySource(source)) {
            copyInto(source, array, arrayIndex);
        }
        else {
            source.copyTo(array, arrayIndex);
        }
    }
    set(_index, _value) {
        return throwReadOnly();
    }
    update(_index, _f) {
        return throwReadOnly();
    }
    updateReturningOld(_index, _f) {
        return throwReadOnly();
    }
    add(_item) {
        return throwReadOnly();
    }
    insert(_index, _item) {
        return throwReadOnly();
    }
    remove(_item) {
        return throwReadOnly();
    }
    removeAt(_index) {
        return throwReadOnly();
    }
    clear() {
        return throwReadOnly();
    }
    /** Detached shallow copy of the source's elements (FR-055). */
    toArray() {
        const source = this._source;
        return isArraySource(source) ? source.slice() : Array.from(source);
    }
    /**
     * Read-only view over the source's backing array (spec 011 FR-056):
     * zero-copy and live ONLY for runtime array-backed sources (a native array,
     * a `List`, or a source exposing `asReadOnlyJsArray()`). For a custom `IList`
     * source without `asReadOnlyJsArray()`, returns a **shallow snapshot copy**
     * (not live; allocates a new array on each call).
     */
    asReadOnlyJsArray() {
        const source = this._source;
        if (isArraySource(source)) {
            return source;
        }
        return hasAsReadOnlyJsArray(source) ? source.asReadOnlyJsArray() : Array.from(source);
    }
    toJSON() {
        return this.toArray();
    }
    /** .NET's ``System.Collections.ObjectModel.ReadOnlyCollection`1[T]`` text. */
    toString() {
        return collectionTypeName("System.Collections.ObjectModel.ReadOnlyCollection`1", ["T"], this.$typeArguments$ReadOnlyList);
    }
    [Symbol.iterator]() {
        return this._source[Symbol.iterator]();
    }
}
/** `list.AsReadOnly()`: a member call on `null` throws `NullReferenceException`, as .NET does. */
export function asReadOnly(list, typeArguments) {
    if (list === null || list === undefined) {
        throw new NullReferenceException();
    }
    return new ReadOnlyList(list, typeArguments);
}
function isArraySource(source) {
    return Array.isArray(source);
}
function hasAsReadOnlyJsArray(source) {
    return typeof source.asReadOnlyJsArray === "function";
}
