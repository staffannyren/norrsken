import { closeCollectionFor, emptyCollectionFor, canReuseCollectionTypeArguments, } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { at, ImmutableListCore } from "./immutable-list-core.js";
import { throwArgumentNull, throwArgumentOutOfRange, throwOutsideExpectedRange, } from "./throw-helpers.js";
let ImmutableList$rt;
let empty;
/**
 * Mirrors `System.Collections.Immutable.ImmutableList<T>` (spec 011 FR-054)
 * over `ImmutableListCore` (copy-on-write with W4-11's tip-append sharing);
 * `ImmutableArray<T>` is its sibling over the same core (W4-66). Mutators
 * return the receiver where .NET does (probed on .NET 10): `remove` /
 * `removeItems` / `removeAll` that remove nothing, `removeRange(i, 0)`,
 * `reverse` of at most one element; `addRange` / `insertRange` of an empty
 * source, `setItem` of an equal value and `sort()` return a new list; `clear`
 * returns `empty()`.
 */
export class ImmutableList extends ImmutableListCore {
    /** Internal: the factories and mutators build every instance (C# has no public constructor). */
    constructor(items, count, typeArguments) {
        super(items, count);
        Object.defineProperty(this, "$typeArguments$ImmutableList", { value: typeArguments });
    }
    /** `ImmutableList<T>.Empty`, `Create()`: one instance, built on first read. */
    static empty(typeArguments) {
        if (typeArguments) {
            return emptyCollectionFor(ImmutableList.$runtimeType, typeArguments, () => new ImmutableList([], 0, typeArguments));
        }
        empty ??= new ImmutableList([], 0, undefined);
        // The one empty instance serves every `T`: it holds no element.
        return empty;
    }
    /** `Create(params T[])`, collection expressions: takes ownership of the array (the compiler passes a fresh literal). */
    static of(items, typeArguments) {
        return items.length === 0
            ? ImmutableList.empty(typeArguments)
            : new ImmutableList(items, items.length, typeArguments ?? undefined);
    }
    /** `CreateRange`, `ToImmutableList()`: a copy, or `items` itself when it is an `ImmutableList`. */
    static from(items, typeArguments) {
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        if (items instanceof ImmutableList &&
            canReuseCollectionTypeArguments(items.$typeArguments$ImmutableList, typeArguments)) {
            // `instanceof` cannot narrow the element type: an `ImmutableList` passed as `Iterable<T>` holds `T`s.
            return items;
        }
        const copy = [...items];
        return ImmutableList.of(copy, typeArguments);
    }
    static get $runtimeType() {
        ImmutableList$rt ??= {
            kind: "collection",
            collection: "ImmutableList",
            name: "ImmutableList",
            fullName: "System.Collections.Immutable.ImmutableList",
            namespace: "System.Collections.Immutable",
            ctor: ImmutableList,
            typeArguments: [],
            variance: ["invariant"],
            interfaces: [
                { collection: "IImmutableList", arguments: [0] },
                { collection: "IReadOnlyList", arguments: [0] },
                { collection: "IReadOnlyCollection", arguments: [0] },
                { collection: "IList", arguments: [0] },
                { collection: "ICollection", arguments: [0] },
            ],
            test: (value) => value instanceof ImmutableList,
            closeFor: (instance) => closeCollectionFor(ImmutableList.$runtimeType, instance),
        };
        return ImmutableList$rt;
    }
    /** The indexer: `ArgumentOutOfRangeException` (`index`) with .NET's default text, unlike `List`'s. */
    get(index) {
        if (index >>> 0 >= this._count) {
            throwArgumentOutOfRange("index");
        }
        return at(this._items, index);
    }
    indexOf(item, index = 0, count = this._count - index, comparer) {
        return this.search(item, index, count, comparer, "index");
    }
    getRange(index, count) {
        this.checkRange(index, count);
        return this.range(index, count);
    }
    /** `LastIndexOf(item[, index, count[, comparer]])`, checked in .NET's order (see `ImmutableListBuilder.backwardRange`). */
    lastIndexOf(item, index, count, comparer) {
        if (count === undefined && this._count === 0) {
            return -1;
        }
        const start = index ?? this._count - 1;
        const length = count ?? start + 1;
        if (start < 0) {
            throwArgumentOutOfRange("index");
        }
        if (length < 0 || length > this._count) {
            throwArgumentOutOfRange("count");
        }
        if (start >= this._count) {
            return -1;
        }
        if (start - length + 1 < 0) {
            throwOutsideExpectedRange();
        }
        return this.searchBackward(item, start, length, comparer);
    }
    /** A new list even for an empty source, as .NET's. */
    insertRange(index, items) {
        if (index < 0 || index > this._count) {
            throwArgumentOutOfRange("index");
        }
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        return this.inserted(index, [...items]);
    }
    removeAt(index) {
        if (index >>> 0 >= this._count) {
            throwArgumentOutOfRange("index");
        }
        return this.without(index, 1);
    }
    removeRange(index, count) {
        this.checkRange(index, count);
        return this.without(index, count);
    }
    convertAll(converter) {
        if (typeof converter !== "function") {
            throwArgumentNull("converter");
        }
        const converted = this.visible().map((item) => converter(item));
        return new ImmutableList(converted, converted.length, undefined);
    }
    /** .NET's `Array.BinarySearch` order; a comparer failure surfaces unwrapped, as .NET's `ImmutableList` does. */
    binarySearch(item, comparison) {
        return this.searchSorted(item, comparison);
    }
    /** A new list even for an empty source, as .NET's. */
    addRange(items) {
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        return this.append([...items]);
    }
    clear() {
        return ImmutableList.empty(this.$typeArguments$ImmutableList);
    }
    /** Stable, `Comparer<T>.Default` without an argument; a comparer failure throws `InvalidOperationException`, as .NET. */
    sort(comparison) {
        const sorted = this.sortedCopy(comparison);
        return this.derive(sorted, sorted.length);
    }
    /** `CopyTo`: a short array or a negative index throws `ArgumentOutOfRangeException` (`arrayIndex`), as .NET's. */
    copyTo(array, arrayIndex = 0) {
        if (array === null || array === undefined) {
            throwArgumentNull("array");
        }
        if (arrayIndex < 0 || array.length - arrayIndex < this._count) {
            throwArgumentOutOfRange("arrayIndex");
        }
        this.copyInto(array, arrayIndex);
    }
    /** .NET's ``System.Collections.Immutable.ImmutableList`1[T]`` text. */
    toString() {
        return collectionTypeName("System.Collections.Immutable.ImmutableList`1", ["T"], this.$typeArguments$ImmutableList);
    }
    derive(items, count) {
        return count === 0
            ? this.clear()
            : new ImmutableList(items, count, this.$typeArguments$ImmutableList);
    }
    self() {
        return this;
    }
}
