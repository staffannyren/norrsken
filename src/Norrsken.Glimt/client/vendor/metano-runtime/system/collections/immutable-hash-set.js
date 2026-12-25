import { closeCollectionFor, emptyCollectionFor, canReuseCollectionTypeArguments, collectionCopyTypeArguments, } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { defaultEqualityComparerFor } from "./default-comparer.js";
import { ImmutableHashStorage, normalizedComparer } from "./immutable-storage.js";
import * as setAlgebra from "./set-algebra.js";
import { throwArgumentNull } from "./throw-helpers.js";
let ImmutableHashSet$rt;
let empty;
/**
 * Mirrors `System.Collections.Immutable.ImmutableHashSet<T>` (spec 011
 * FR-054): copy-on-write over `immutable-storage.ts`'s append-only keyed store
 * with W4-11's tip-append sharing (an `add` of a new element on the newest
 * version appends in place; every other change copies). Keys by
 * `elementEquals` / `elementHashCode` or the comparer (D18). Enumeration is the
 * version's insertion order (.NET's is its hash order; both are unspecified).
 * Calls that change nothing return the receiver where .NET does (probed on
 * .NET 10): `add` of a present element, `remove` of an absent one, `union` /
 * `except` that change nothing, `withComparer` of the same comparer.
 */
export class ImmutableHashSet {
    /** Internal: the factories and mutators build every instance (C# has no public constructor). */
    constructor(storage, count, typeArguments) {
        Object.defineProperty(this, "_storage", { value: storage });
        Object.defineProperty(this, "_count", { value: count });
        Object.defineProperty(this, "$typeArguments$ImmutableHashSet", { value: typeArguments });
    }
    /** `ImmutableHashSet<T>.Empty`: one instance (default comparer), built on first read. */
    static empty(typeArguments) {
        if (typeArguments) {
            return emptyCollectionFor(ImmutableHashSet.$runtimeType, typeArguments, () => new ImmutableHashSet(new ImmutableHashStorage(null), 0, typeArguments));
        }
        empty ??= new ImmutableHashSet(new ImmutableHashStorage(null), 0, undefined);
        // The one empty instance serves every `T`: it holds no element.
        return empty;
    }
    /** `Create([comparer, ]params T[])`: duplicates collapse. */
    static of(items, comparer, typeArguments) {
        return ImmutableHashSet.build(items, normalizedComparer(comparer), typeArguments ?? undefined);
    }
    /** `CreateRange`, `ToImmutableHashSet()`: a copy, or `items` itself when it is an `ImmutableHashSet` with that comparer. */
    static from(items, comparer, typeArguments) {
        if (items === null || items === undefined) {
            throwArgumentNull("items");
        }
        if (items instanceof ImmutableHashSet &&
            canReuseCollectionTypeArguments(items.$typeArguments$ImmutableHashSet, typeArguments) &&
            items._storage.comparer === normalizedComparer(comparer)) {
            // `instanceof` cannot narrow the element type: an `ImmutableHashSet` passed as `Iterable<T>` holds `T`s.
            return items;
        }
        return ImmutableHashSet.build(items, normalizedComparer(comparer), collectionCopyTypeArguments(items instanceof ImmutableHashSet ? items.$typeArguments$ImmutableHashSet : undefined, typeArguments));
    }
    static get $runtimeType() {
        ImmutableHashSet$rt ??= {
            kind: "collection",
            collection: "ImmutableHashSet",
            name: "ImmutableHashSet",
            fullName: "System.Collections.Immutable.ImmutableHashSet",
            namespace: "System.Collections.Immutable",
            ctor: ImmutableHashSet,
            typeArguments: [],
            variance: ["invariant"],
            interfaces: [
                { collection: "IImmutableSet", arguments: [0] },
                { collection: "IReadOnlySet", arguments: [0] },
                { collection: "IReadOnlyCollection", arguments: [0] },
                { collection: "ISet", arguments: [0] },
                { collection: "ICollection", arguments: [0] },
            ],
            test: (value) => value instanceof ImmutableHashSet,
            closeFor: (instance) => closeCollectionFor(ImmutableHashSet.$runtimeType, instance),
        };
        return ImmutableHashSet$rt;
    }
    static build(items, comparer, typeArguments) {
        let storage = new ImmutableHashStorage(comparer);
        let count = 0;
        for (const item of items) {
            if (storage.find(item, count) < 0) {
                storage = storage.append(count++, item, true);
            }
        }
        return count === 0 && comparer === null
            ? ImmutableHashSet.empty(typeArguments)
            : new ImmutableHashSet(storage, count, typeArguments);
    }
    get count() {
        return this._count;
    }
    get isEmpty() {
        return this._count === 0;
    }
    /** The argument comparer, or `defaultEqualityComparer` (`EqualityComparer<T>.Default`). */
    get keyComparer() {
        return this._storage.comparer ?? defaultEqualityComparerFor();
    }
    contains(item) {
        return this._storage.find(item, this._count) >= 0;
    }
    /**
     * `TryGetValue`: the stored element equal to `equalValue`, or `equalValue` itself on a
     * miss, as .NET assigns `actualValue = equalValue`. The compiler's `default(T)` argument
     * (D30) is not read.
     */
    tryGetValue(equalValue, _defaultValue) {
        const position = this._storage.find(equalValue, this._count);
        return position < 0 ? [false, equalValue] : [true, this._storage.entryAt(position)[0]];
    }
    add(item) {
        if (this.contains(item)) {
            return this;
        }
        return new ImmutableHashSet(this._storage.append(this._count, item, true), this._count + 1, this.$typeArguments$ImmutableHashSet);
    }
    remove(item) {
        const position = this._storage.find(item, this._count);
        if (position < 0) {
            return this;
        }
        const items = this.toArray();
        items.splice(position, 1);
        return this.copyOf(items);
    }
    /** `Clear`: the receiver when empty, else the empty set with this set's comparer. */
    clear() {
        if (this._count === 0) {
            return this;
        }
        return this._storage.comparer === null
            ? ImmutableHashSet.empty(this.$typeArguments$ImmutableHashSet)
            : ImmutableHashSet.build([], this._storage.comparer, this.$typeArguments$ImmutableHashSet);
    }
    union(other) {
        let result = this;
        for (const item of argumentOther(other)) {
            result = result.add(item);
        }
        return result;
    }
    /** A new set unless this one is empty (.NET builds the intersection even when it keeps everything). */
    intersect(other) {
        const others = this.distinct(argumentOther(other));
        return this.copyKeeping((item) => others.contains(item));
    }
    except(other) {
        let result = this;
        for (const item of argumentOther(other)) {
            result = result.remove(item);
        }
        return result;
    }
    /** Always a new set, as .NET's (probed: `SymmetricExcept([])` is not the receiver). */
    symmetricExcept(other) {
        const others = this.distinct(argumentOther(other));
        const kept = this.copyKeeping((item) => !others.contains(item));
        let result = kept;
        for (const item of others) {
            if (!this.contains(item)) {
                result = result.add(item);
            }
        }
        return result;
    }
    /** The same elements under `comparer` (`null`: the default); the receiver when the comparer is the same. */
    withComparer(comparer) {
        const target = normalizedComparer(comparer);
        if (target === this._storage.comparer) {
            return this;
        }
        return ImmutableHashSet.build(this, target, this.$typeArguments$ImmutableHashSet);
    }
    isSubsetOf(other) {
        return setAlgebra.isSubsetOf(this, other, (items) => this.distinct(items));
    }
    isSupersetOf(other) {
        return setAlgebra.isSupersetOf(this, other);
    }
    isProperSubsetOf(other) {
        return setAlgebra.isProperSubsetOf(this, other, (items) => this.distinct(items));
    }
    isProperSupersetOf(other) {
        return setAlgebra.isProperSupersetOf(this, other, (items) => this.distinct(items));
    }
    overlaps(other) {
        return setAlgebra.overlaps(this, other);
    }
    setEquals(other) {
        return setAlgebra.setEquals(this, other, (items) => this.distinct(items));
    }
    /** A detached copy in enumeration order. */
    toArray() {
        return this._storage.visible(this._count).map(([item]) => item);
    }
    toJSON() {
        return this.toArray();
    }
    /** .NET's ``System.Collections.Immutable.ImmutableHashSet`1[T]`` text. */
    toString() {
        return collectionTypeName("System.Collections.Immutable.ImmutableHashSet`1", ["T"], this.$typeArguments$ImmutableHashSet);
    }
    [Symbol.iterator]() {
        return new ImmutableHashSetIterator(this._storage.entries, this._count);
    }
    /** Always a copy of the elements `keep` accepts (except for an empty set). */
    copyKeeping(keep) {
        return this._count === 0 ? this : this.copyOf(this.toArray().filter(keep));
    }
    copyOf(items) {
        return new ImmutableHashSet(ImmutableHashStorage.of(this._storage.comparer, items.map((item) => [item, true])), items.length, this.$typeArguments$ImmutableHashSet);
    }
    /** `other` as a set with this set's comparer, so it is deduplicated by this set's rule. */
    distinct(items) {
        return ImmutableHashSet.from(items, this._storage.comparer);
    }
}
/** An index walk over a version's first `count` entries (nothing can change them). */
class ImmutableHashSetIterator {
    _entries;
    _count;
    _index;
    constructor(entries, count) {
        this._entries = entries;
        this._count = count;
        this._index = 0;
    }
    next() {
        if (this._index >= this._count) {
            return { done: true, value: undefined };
        }
        return { done: false, value: entryOf(this._entries, this._index++)[0] };
    }
}
function argumentOther(other) {
    if (other === null || other === undefined) {
        throwArgumentNull("other");
    }
    return other;
}
/** The entry at a position below the version's count: `noUncheckedIndexedAccess` cannot see the bound. */
function entryOf(entries, index) {
    return entries[index];
}
