import { closeCollectionFor, emptyCollectionFor, canReuseCollectionTypeArguments, } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { comparisonOf, } from "./default-comparer.js";
import { at, ImmutableListCore } from "./immutable-list-core.js";
import { binarySearch } from "./sorted-array.js";
import { throwArgumentNull, throwArgumentOutOfRange, throwArrayTooSmall, throwCompareFailed, throwIndexOutsideArray, throwInvalidRange, throwNegative, throwNegativeDestinationIndex, } from "./throw-helpers.js";
let ImmutableArray$rt;
let empty;
/**
 * Mirrors `System.Collections.Immutable.ImmutableArray<T>` (spec 011 FR-054,
 * OD-17 as amended by W4-66): a sibling of `ImmutableList` over the same
 * `ImmutableListCore`, so `instanceof ImmutableList` is `false` on it, as
 * `is ImmutableList<T>` in .NET. It differs where .NET 10's `ImmutableArray<T>`
 * does (probed 2026-11-19): an `IndexOutOfRangeException` indexer, `Array.Copy`'s
 * `copyTo` checks, a wrapped `binarySearch` comparer failure, `sort()` and an
 * empty `addRange` / `insertRange` returning the receiver, .NET's parameter
 * names (`startIndex`, `start`, `length`) and its own `toString()` text.
 */
export class ImmutableArray extends ImmutableListCore {
    /** Internal: the factories and mutators build every instance. */
    constructor(items, count, typeArguments) {
        super(items, count);
        Object.defineProperty(this, "$typeArguments$ImmutableArray", { value: typeArguments });
    }
    /** `ImmutableArray<T>.Empty`, `ImmutableArray.Create<T>()`: one instance, built on first read. */
    static empty(typeArguments) {
        if (typeArguments) {
            return emptyCollectionFor(ImmutableArray.$runtimeType, typeArguments, () => ImmutableArray.of([], typeArguments));
        }
        empty ??= new ImmutableArray([], 0, undefined);
        // The one empty instance serves every `T`: it holds no element.
        return empty;
    }
    /** `Create(params T[])`, collection expressions: takes ownership of the array (the compiler passes a fresh literal). */
    static of(items, typeArguments) {
        return new ImmutableArray(items, items.length, typeArguments ?? undefined);
    }
    /** `CreateRange`, `ToImmutableArray()`, `Create(array)`: a copy, or `items` itself when it is an `ImmutableArray`. */
    static from(items, typeArguments) {
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        if (items instanceof ImmutableArray &&
            canReuseCollectionTypeArguments(items.$typeArguments$ImmutableArray, typeArguments)) {
            // `instanceof` cannot narrow the element type: an `ImmutableArray` passed as `Iterable<T>` holds `T`s.
            return items;
        }
        const copy = [...items];
        return new ImmutableArray(copy, copy.length, typeArguments ?? undefined);
    }
    /**
     * `ImmutableArray.Create(items, start, length)`: a copy of the range, checked
     * as .NET 10 checks it (`items`, then `start`, then `length`).
     */
    static fromRange(items, start, length, typeArguments) {
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        if (start < 0 || start > items.length) {
            throwArgumentOutOfRange("start");
        }
        if (length < 0 || start + length > items.length) {
            throwArgumentOutOfRange("length");
        }
        const copy = items.slice(start, start + length);
        return new ImmutableArray(copy, copy.length, typeArguments ?? undefined);
    }
    static get $runtimeType() {
        ImmutableArray$rt ??= {
            kind: "collection",
            collection: "ImmutableArray",
            name: "ImmutableArray",
            fullName: "System.Collections.Immutable.ImmutableArray",
            namespace: "System.Collections.Immutable",
            ctor: ImmutableArray,
            typeArguments: [],
            variance: ["invariant"],
            interfaces: [
                { collection: "IImmutableList", arguments: [0] },
                { collection: "IReadOnlyList", arguments: [0] },
                { collection: "IReadOnlyCollection", arguments: [0] },
                { collection: "IList", arguments: [0] },
                { collection: "ICollection", arguments: [0] },
            ],
            test: (value) => value instanceof ImmutableArray,
            closeFor: (instance) => closeCollectionFor(ImmutableArray.$runtimeType, instance),
        };
        return ImmutableArray$rt;
    }
    /** The indexer: `IndexOutOfRangeException` (`Index was outside the bounds of the array.`), a negative index included. */
    get(index) {
        if (index >>> 0 >= this._count) {
            throwIndexOutsideArray();
        }
        return at(this._items, index);
    }
    /** `IndexOf(item[, startIndex[, count[, comparer]]])`: .NET names the start `startIndex`. */
    indexOf(item, index = 0, count = this._count - index, comparer) {
        return this.search(item, index, count, comparer, "startIndex");
    }
    /** `Slice(start, length)`: .NET names the arguments `start` and `length`. */
    getRange(index, count) {
        this.checkSpan(index, count, "start");
        return this.range(index, count);
    }
    /**
     * `LastIndexOf(item[, startIndex[, count[, comparer]]])`, checked as .NET's:
     * `(0, 0)`, and an empty array without a count from start 0, find nothing; otherwise
     * `startIndex` must be inside the array and `count` must not run past its start.
     */
    lastIndexOf(item, index, count, comparer) {
        if (this._count === 0 && count === undefined && (index === undefined || index === 0)) {
            return -1;
        }
        const start = index ?? this._count - 1;
        const length = count ?? start + 1;
        if (start === 0 && length === 0) {
            return -1;
        }
        if (start < 0 || start >= this._count) {
            throwArgumentOutOfRange("startIndex");
        }
        if (length < 0 || start - length + 1 < 0) {
            throwArgumentOutOfRange("count");
        }
        return this.searchBackward(item, start, length, comparer);
    }
    /** The receiver for an empty source, as .NET's. */
    insertRange(index, items) {
        if (index < 0 || index > this._count) {
            throwArgumentOutOfRange("index");
        }
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        const copy = [...items];
        return copy.length === 0 ? this : this.inserted(index, copy);
    }
    /** `RemoveRange(index, 1)`, as .NET's: an index at the end reports `length`. */
    removeAt(index) {
        return this.removeRange(index, 1);
    }
    /** .NET names the arguments `index` and `length`. */
    removeRange(index, count) {
        this.checkSpan(index, count, "index");
        return this.without(index, count);
    }
    /** .NET's `Array.BinarySearch`: a comparer failure throws `InvalidOperationException` with the failure as inner. */
    binarySearch(item, comparison) {
        try {
            return this.searchSorted(item, comparison);
        }
        catch (error) {
            throwCompareFailed(error);
        }
    }
    /**
     * `BinarySearch(index, length, item[, comparer])`: `Array.BinarySearch`'s range checks
     * (`index`, `length`, then the pair), then the search over `[index, index + length)`.
     */
    binarySearchRange(index, length, item, comparison) {
        if (index < 0) {
            throwNegative("index");
        }
        if (length < 0) {
            throwNegative("length");
        }
        if (this._count - index < length) {
            throwInvalidRange();
        }
        try {
            return binarySearch(this._items, index, length, item, comparisonOf(comparison));
        }
        catch (error) {
            throwCompareFailed(error);
        }
    }
    /** The receiver for an empty source, as .NET's. */
    addRange(items) {
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        const copy = [...items];
        return copy.length === 0 ? this : this.append(copy);
    }
    clear() {
        return ImmutableArray.empty();
    }
    /**
     * The receiver when already in order: .NET scans adjacent pairs first (a
     * comparer failure there surfaces unwrapped), then sorts a copy as `Array.Sort`
     * does (a failure there is wrapped in `InvalidOperationException`).
     */
    sort(comparison) {
        if (this.isInOrder(comparison)) {
            return this;
        }
        const sorted = this.sortedCopy(comparison);
        return this.derive(sorted, sorted.length);
    }
    /** `Array.Copy`'s checks: `destinationArray`, then `destinationIndex`, then the length. */
    copyTo(array, arrayIndex = 0) {
        if (array === null || array === undefined) {
            throwArgumentNull("destinationArray");
        }
        if (arrayIndex < 0) {
            throwNegativeDestinationIndex(arrayIndex);
        }
        if (array.length - arrayIndex < this._count) {
            throwArrayTooSmall();
        }
        this.copyInto(array, arrayIndex);
    }
    /** .NET's ``System.Collections.Immutable.ImmutableArray`1[T]`` text. */
    toString() {
        return collectionTypeName("System.Collections.Immutable.ImmutableArray`1", ["T"], this.$typeArguments$ImmutableArray);
    }
    derive(items, count) {
        return new ImmutableArray(items, count, this.$typeArguments$ImmutableArray);
    }
    self() {
        return this;
    }
    /** `start` inside `0..count` (`startName`), then `length` within the rest (`length`), as .NET's checks. */
    checkSpan(start, length, startName) {
        if (start < 0 || start > this._count) {
            throwArgumentOutOfRange(startName);
        }
        if (length < 0 || start + length > this._count) {
            throwArgumentOutOfRange("length");
        }
    }
    /** Whether no adjacent pair is out of order under `comparison`. */
    isInOrder(comparison) {
        const compare = comparisonOf(comparison);
        for (let index = 1; index < this._count; index++) {
            if (compare(at(this._items, index - 1), at(this._items, index)) > 0) {
                return false;
            }
        }
        return true;
    }
}
