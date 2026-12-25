/**
 * The keyed store shared by `Dictionary`, `HashSet` and (stage 011h)
 * `ConcurrentDictionary` and the hashed immutable classes (spec 011 D24,
 * contracts/runtime-collections.md § `hash-core.ts`). Internal: not re-exported
 * by the collections barrel.
 *
 * Entries live in one native `Map` keyed by each entry's stored key, so
 * enumeration is in insertion order and tolerates mutation the way a `Map`
 * does. A key whose equality is identity (a primitive, an object without
 * `equals`) is the `Map` key itself; a key that can equal another object (a
 * record, a box, a `Decimal`, a Temporal value) is found through a hash index
 * of stored keys first. With a user comparer every key goes through the index.
 * The core validates nothing and keeps no version: its owners do both.
 */
import { defaultEqualityComparer, elementEquals, elementHashCode, equalsByValue, } from "./default-comparer.js";
/** The result of a lookup that found no stored key (an object literal: no module-load call). */
const MISSING = { missing: true };
function isMissing(stored) {
    return stored === MISSING;
}
export class HashCore {
    constructor(comparer) {
        Object.defineProperty(this, "comparer", {
            value: comparer === defaultEqualityComparer ? null : (comparer ?? null),
        });
        Object.defineProperty(this, "_entries", { value: new Map() });
        Object.defineProperty(this, "_index", { value: undefined, writable: true });
    }
    get size() {
        return this._entries.size;
    }
    /*
     * Every member takes one of two paths (spec 011 R2: one `Map` probe per operation on
     * the direct path). A key that can only equal itself (a primitive, a function, an object
     * without value equality) with no user comparer is the `Map` key itself; any other key
     * is first resolved through the hash index to the stored key equal to it.
     */
    has(key) {
        return this._direct(key) ? this._entries.has(key) : !isMissing(this._find(key));
    }
    /** The value stored under `key`; `undefined` only on a miss (or a stored `undefined`). */
    get(key) {
        if (this._direct(key)) {
            return this._entries.get(key);
        }
        const stored = this._find(key);
        return isMissing(stored) ? undefined : this._entries.get(stored);
    }
    /** The stored key equal to `key` (`HashSet.TryGetValue`), `undefined` on a miss. */
    findKey(key) {
        if (this._direct(key)) {
            return this._entries.has(key) ? key : undefined;
        }
        const stored = this._find(key);
        return isMissing(stored) ? undefined : stored;
    }
    /** Stores `value` under `key`: `true` when inserted; an overwrite keeps the entry's position. */
    set(key, value) {
        const entries = this._entries;
        if (this._direct(key)) {
            const size = entries.size;
            entries.set(key, value);
            return entries.size !== size;
        }
        const stored = this._find(key);
        if (!isMissing(stored)) {
            entries.set(stored, value);
            return false;
        }
        entries.set(key, value);
        this._bucketOf(this._hash(key)).push(key);
        return true;
    }
    /**
     * Appends `element` to the array stored under `key`, storing a new array when there is none:
     * a `get` and a `set` in one lookup, for the groupings of `groupBy`, `toLookup` and `join`.
     */
    append(key, element) {
        const entries = this._entries;
        if (this._direct(key)) {
            const bucket = entries.get(key);
            if (bucket === undefined) {
                entries.set(key, [element]);
            }
            else {
                bucket.push(element);
            }
            return;
        }
        const stored = this._find(key);
        if (!isMissing(stored)) {
            entries.get(stored).push(element);
            return;
        }
        entries.set(key, [element]);
        this._bucketOf(this._hash(key)).push(key);
    }
    delete(key) {
        if (this._direct(key)) {
            return this._entries.delete(key);
        }
        const stored = this._find(key);
        if (isMissing(stored)) {
            return false;
        }
        this._entries.delete(stored);
        this._unindex(stored);
        return true;
    }
    clear() {
        this._entries.clear();
        this._index = undefined;
    }
    /** An O(n) copy: same comparer, same enumeration order. */
    clone() {
        const copy = new HashCore(this.comparer);
        for (const [key, value] of this._entries) {
            copy._entries.set(key, value);
        }
        if (this._index !== undefined) {
            copy._index = new Map(Array.from(this._index, ([hash, keys]) => [hash, keys.slice()]));
        }
        return copy;
    }
    /** `[key, value]` in insertion order; never throws while the core changes. */
    [Symbol.iterator]() {
        return this._entries.entries();
    }
    /** The stored keys, in insertion order. */
    keys() {
        return this._entries.keys();
    }
    /** The stored values, in insertion order. */
    values() {
        return this._entries.values();
    }
    /** Whether `key` is its own `Map` key: no user comparer, and identity is its equality. */
    _direct(key) {
        return (this.comparer === null && (typeof key !== "object" || key === null || !equalsByValue(key)));
    }
    /** The stored key the index holds for `key`, or `MISSING`. */
    _find(key) {
        const bucket = this._index?.get(this._hash(key));
        if (bucket === undefined) {
            return MISSING;
        }
        for (const stored of bucket) {
            if (this._equals(stored, key)) {
                return stored;
            }
        }
        return MISSING;
    }
    _hash(key) {
        return this.comparer === null ? elementHashCode(key) : this.comparer.getHashCode(key);
    }
    _equals(stored, key) {
        return this.comparer === null ? elementEquals(stored, key) : this.comparer.equals(stored, key);
    }
    _bucketOf(hash) {
        this._index ??= new Map();
        const known = this._index.get(hash);
        if (known !== undefined) {
            return known;
        }
        const created = [];
        this._index.set(hash, created);
        return created;
    }
    _unindex(stored) {
        const hash = this._hash(stored);
        const bucket = this._index?.get(hash);
        if (bucket === undefined) {
            return;
        }
        const position = bucket.indexOf(stored);
        if (position >= 0) {
            bucket.splice(position, 1);
        }
        if (bucket.length === 0) {
            this._index?.delete(hash);
        }
    }
}
