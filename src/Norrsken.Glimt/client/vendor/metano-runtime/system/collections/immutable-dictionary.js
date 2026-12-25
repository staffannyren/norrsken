import { closeCollectionFor, emptyCollectionFor, canReuseCollectionTypeArguments, collectionCopyTypeArguments, } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { defaultEqualityComparerFor, elementEquals, } from "./default-comparer.js";
import { KeyCollection, ValueCollection } from "./dictionary-views.js";
import { ImmutableHashStorage, normalizedComparer } from "./immutable-storage.js";
import { requireKey, throwArgumentNull, throwImmutableDuplicateKey, throwKeyNotFound, } from "./throw-helpers.js";
let ImmutableDictionary$rt;
let empty;
/**
 * Mirrors `System.Collections.Immutable.ImmutableDictionary<TKey, TValue>`
 * (spec 011 FR-054): copy-on-write over `immutable-storage.ts`'s append-only
 * keyed store with W4-11's tip-append sharing: an insertion of a new key on
 * the newest version appends in place; every other change copies, and an
 * existing key's value is never overwritten in a shared store. Keys by
 * `elementEquals` / `elementHashCode` or the key comparer; values by the value
 * comparer. Calls that change nothing return the receiver where .NET does
 * (probed on .NET 10).
 */
export class ImmutableDictionary {
    /** Internal: the factories and mutators build every instance (C# has no public constructor). */
    constructor(storage, count, valueComparer, typeArguments) {
        Object.defineProperty(this, "_storage", { value: storage });
        Object.defineProperty(this, "_count", { value: count });
        Object.defineProperty(this, "_valueComparer", { value: valueComparer });
        Object.defineProperty(this, "_keys", { value: undefined, writable: true });
        Object.defineProperty(this, "_values", { value: undefined, writable: true });
        Object.defineProperty(this, "$typeArguments$ImmutableDictionary", { value: typeArguments });
    }
    /** `ImmutableDictionary<K, V>.Empty`: one instance (default comparers), built on first read. */
    static empty(typeArguments) {
        if (typeArguments) {
            return emptyCollectionFor(ImmutableDictionary.$runtimeType, typeArguments, () => new ImmutableDictionary(new ImmutableHashStorage(null), 0, null, typeArguments));
        }
        empty ??= new ImmutableDictionary(new ImmutableHashStorage(null), 0, null, undefined);
        // The one empty instance serves every `K` / `V`: it holds no entry.
        return empty;
    }
    /** `ImmutableDictionary.Create<K, V>([keyComparer[, valueComparer]])`. */
    static create(keyComparer, valueComparer, typeArguments) {
        if (normalizedComparer(keyComparer) === null && normalizedComparer(valueComparer) === null) {
            return ImmutableDictionary.empty(typeArguments);
        }
        return new ImmutableDictionary(new ImmutableHashStorage(normalizedComparer(keyComparer)), 0, normalizedComparer(valueComparer), typeArguments ?? undefined);
    }
    /**
     * `CreateRange`, `ToImmutableDictionary()`: add semantics (a repeated key with
     * a different value throws), or `entries` itself when it is an
     * `ImmutableDictionary` with those comparers.
     */
    static from(entries, keyComparer, valueComparer, typeArguments) {
        if (entries === null || entries === undefined) {
            throwArgumentNull("items");
        }
        if (entries instanceof ImmutableDictionary &&
            canReuseCollectionTypeArguments(entries.$typeArguments$ImmutableDictionary, typeArguments) &&
            entries._storage.comparer === normalizedComparer(keyComparer) &&
            entries._valueComparer === normalizedComparer(valueComparer)) {
            // `instanceof` cannot narrow the type arguments: an `ImmutableDictionary` passed as entries holds `[K, V]`s.
            return entries;
        }
        return ImmutableDictionary.create(keyComparer, valueComparer, collectionCopyTypeArguments(entries instanceof ImmutableDictionary
            ? entries.$typeArguments$ImmutableDictionary
            : undefined, typeArguments)).addRange(entries);
    }
    static fromSelectors(source, keySelector, valueSelector, keyComparer, valueComparer, typeArguments) {
        if (source === null || source === undefined) {
            throwArgumentNull("source");
        }
        if (typeof keySelector !== "function") {
            throwArgumentNull("keySelector");
        }
        const entries = [];
        for (const item of source) {
            entries.push([keySelector(item), valueSelector ? valueSelector(item) : item]);
        }
        return ImmutableDictionary.create(keyComparer, valueComparer, typeArguments).addRange(entries);
    }
    static get $runtimeType() {
        ImmutableDictionary$rt ??= {
            kind: "collection",
            collection: "ImmutableDictionary",
            name: "ImmutableDictionary",
            fullName: "System.Collections.Immutable.ImmutableDictionary",
            namespace: "System.Collections.Immutable",
            ctor: ImmutableDictionary,
            typeArguments: [],
            variance: ["invariant", "invariant"],
            interfaces: [
                { collection: "IImmutableDictionary", arguments: [0, 1] },
                { collection: "IReadOnlyDictionary", arguments: [0, 1] },
                { collection: "IDictionary", arguments: [0, 1] },
                { collection: "ICollection", arguments: null },
                { collection: "IReadOnlyCollection", arguments: null },
            ],
            test: (value) => value instanceof ImmutableDictionary,
            closeFor: (instance) => closeCollectionFor(ImmutableDictionary.$runtimeType, instance),
        };
        return ImmutableDictionary$rt;
    }
    get count() {
        return this._count;
    }
    get isEmpty() {
        return this._count === 0;
    }
    get keyComparer() {
        return this._storage.comparer ?? defaultEqualityComparerFor();
    }
    get valueComparer() {
        return this._valueComparer ?? defaultEqualityComparerFor();
    }
    get keys() {
        return (this._keys ??= new KeyCollection(this));
    }
    get values() {
        return (this._values ??= new ValueCollection(this));
    }
    get(key) {
        const position = this.find(requireKey(key));
        if (position < 0) {
            throwKeyNotFound(key);
        }
        return this.entryAt(position)[1];
    }
    containsKey(key) {
        return this.find(requireKey(key)) >= 0;
    }
    containsValue(value) {
        return this._storage
            .visible(this._count)
            .some(([, candidate]) => this.valuesEqual(candidate, value));
    }
    contains(pair) {
        const position = this.find(requireKey(pair[0]));
        return position >= 0 && this.valuesEqual(this.entryAt(position)[1], pair[1]);
    }
    /** `TryGetValue`: the value, or the caller's `default(V)` on a miss (D30). */
    tryGetValue(key, missingValue) {
        const position = this.find(requireKey(key));
        return position < 0 ? [false, missingValue] : [true, this.entryAt(position)[1]];
    }
    /** `TryGetKey`: the stored key equal to `equalKey`, or `equalKey` itself on a miss, as .NET's (the `default(K)` argument, D30, is not read). */
    tryGetKey(equalKey, _defaultValue) {
        if (equalKey === null || equalKey === undefined) {
            throwArgumentNull("equalKey");
        }
        const position = this.find(equalKey);
        return position < 0 ? [false, equalKey] : [true, this.entryAt(position)[0]];
    }
    getValueOrDefault(key, defaultValue) {
        return this.tryGetValue(key, defaultValue)[1];
    }
    /** The receiver when `key` holds an equal value; `ArgumentException` when it holds a different one. */
    add(key, value) {
        const position = this.find(requireKey(key));
        if (position >= 0) {
            return this.valuesEqual(this.entryAt(position)[1], value)
                ? this
                : throwImmutableDuplicateKey(key);
        }
        return this.appended(key, value);
    }
    addRange(pairs) {
        let result = this;
        for (const [key, value] of argument(pairs, "pairs")) {
            result = result.add(key, value);
        }
        return result;
    }
    /** Insert or replace; the receiver when `key` already holds an equal value. A replacement copies (W4-11). */
    setItem(key, value) {
        const position = this.find(requireKey(key));
        if (position < 0) {
            return this.appended(key, value);
        }
        if (this.valuesEqual(this.entryAt(position)[1], value)) {
            return this;
        }
        const entries = this._storage.visible(this._count);
        entries[position] = [this.entryAt(position)[0], value];
        return this.copyOf(entries);
    }
    /** Last value wins; the receiver when nothing changes. */
    setItems(pairs) {
        let result = this;
        for (const [key, value] of argument(pairs, "items")) {
            result = result.setItem(key, value);
        }
        return result;
    }
    remove(key) {
        const position = this.find(requireKey(key));
        if (position < 0) {
            return this;
        }
        const entries = this._storage.visible(this._count);
        entries.splice(position, 1);
        return this.copyOf(entries);
    }
    removeRange(keys) {
        let result = this;
        for (const key of argument(keys, "keys")) {
            result = result.remove(key);
        }
        return result;
    }
    /** `Clear`: the empty dictionary with this one's comparers. */
    clear() {
        if (this._storage.comparer === null && this._valueComparer === null) {
            return ImmutableDictionary.empty(this.$typeArguments$ImmutableDictionary);
        }
        return ImmutableDictionary.create(this._storage.comparer, this._valueComparer, this.$typeArguments$ImmutableDictionary);
    }
    /** The same entries under new comparers; the receiver when both are the same. */
    withComparers(keyComparer, valueComparer) {
        const keys = normalizedComparer(keyComparer);
        const values = valueComparer === undefined ? this._valueComparer : normalizedComparer(valueComparer);
        if (keys === this._storage.comparer && values === this._valueComparer) {
            return this;
        }
        if (keys === this._storage.comparer) {
            return new ImmutableDictionary(this._storage, this._count, values, this.$typeArguments$ImmutableDictionary);
        }
        return ImmutableDictionary.create(keys, values, this.$typeArguments$ImmutableDictionary).addRange(this._storage.visible(this._count));
    }
    /** `String(key)` → value. */
    toJSON() {
        const json = {};
        for (const [key, value] of this._storage.visible(this._count)) {
            json[String(key)] = value;
        }
        return json;
    }
    /** .NET's ``System.Collections.Immutable.ImmutableDictionary`2[TKey,TValue]`` text. */
    toString() {
        return collectionTypeName("System.Collections.Immutable.ImmutableDictionary`2", ["TKey", "TValue"], this.$typeArguments$ImmutableDictionary);
    }
    [Symbol.iterator]() {
        return new ImmutableDictionaryIterator(this._storage.entries, this._count);
    }
    find(key) {
        return this._storage.find(key, this._count);
    }
    entryAt(position) {
        return this._storage.entryAt(position);
    }
    valuesEqual(a, b) {
        return this._valueComparer === null ? elementEquals(a, b) : this._valueComparer.equals(a, b);
    }
    /** W4-11: a new key appends in place when this version owns the store's tip, else after a copy. */
    appended(key, value) {
        return new ImmutableDictionary(this._storage.append(this._count, key, value), this._count + 1, this._valueComparer, this.$typeArguments$ImmutableDictionary);
    }
    copyOf(entries) {
        if (entries.length === 0) {
            return this.clear();
        }
        return new ImmutableDictionary(ImmutableHashStorage.of(this._storage.comparer, entries), entries.length, this._valueComparer, this.$typeArguments$ImmutableDictionary);
    }
}
/** An index walk over a version's first `count` entries (nothing can change them). */
class ImmutableDictionaryIterator {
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
        // A position below the version's count: `noUncheckedIndexedAccess` cannot see the bound.
        return { done: false, value: this._entries[this._index++] };
    }
}
function argument(value, paramName) {
    if (value === null || value === undefined) {
        throwArgumentNull(paramName);
    }
    return value;
}
