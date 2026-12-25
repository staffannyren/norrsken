import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { elementEquals } from "./default-comparer.js";
import { KeyCollection, ValueCollection } from "./dictionary-views.js";
import { HashCore } from "./hash-core.js";
import { throwArgumentNull, throwDuplicateKey, throwKeyNotFound, throwModified, throwNegative, requireKey } from "./throw-helpers.js";
let Dictionary$rt;
class Dictionary {
  /** Hand-written TS: `entries` are added (a duplicate key throws). */
  constructor(entries, comparer, typeArguments) {
    Object.defineProperty(this, "_store", { value: new HashCore(comparer) }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "_keys", { value: void 0, writable: !0 }), Object.defineProperty(this, "_values", { value: void 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$Dictionary", {
      value: typeArguments ?? void 0
    }), entries != null && this.initAdd(entries);
  }
  /** `{ { k, v } }`: add semantics, a duplicate key throws. */
  static of(entries, comparer, typeArguments) {
    return new Dictionary(entries, comparer, typeArguments);
  }
  /** `{ [k] = v }`: indexer semantics, the last value for a key wins. */
  static assign(entries, comparer, typeArguments) {
    return new Dictionary(null, comparer, typeArguments).initAssign(entries);
  }
  /** The copy constructors (`IDictionary` or `IEnumerable<KeyValuePair>` source). */
  static from(source, comparer, typeArguments) {
    return source == null && throwArgumentNull("collection"), new Dictionary(source, comparer, typeArguments);
  }
  /** `new Dictionary<K, V>(capacity[, comparer])`: the capacity is evaluated and validated once. */
  static withCapacity(capacity, comparer, typeArguments) {
    return capacity < 0 && throwNegative("capacity"), new Dictionary(null, comparer, typeArguments);
  }
  /** The runtime type descriptor of the open `Dictionary<K, V>`: a data literal, built on first read. */
  static get $runtimeType() {
    return Dictionary$rt ??= {
      kind: "collection",
      collection: "Dictionary",
      name: "Dictionary",
      fullName: "System.Collections.Generic.Dictionary",
      namespace: "System.Collections.Generic",
      ctor: Dictionary,
      typeArguments: [],
      variance: ["invariant", "invariant"],
      interfaces: [
        { collection: "IDictionary", arguments: [0, 1] },
        { collection: "IReadOnlyDictionary", arguments: [0, 1] },
        { collection: "ICollection", arguments: null },
        { collection: "IReadOnlyCollection", arguments: null }
      ],
      test: (value) => value instanceof Dictionary,
      closeFor: (instance) => closeCollectionFor(Dictionary.$runtimeType, instance)
    }, Dictionary$rt;
  }
  get count() {
    return this._store.size;
  }
  get isReadOnly() {
    return !1;
  }
  /** A live view of the keys, created once (`dict.keys === dict.keys`, as on .NET). */
  get keys() {
    return this._keys ??= new KeyCollection(this), this._keys;
  }
  /** A live view of the values, created once. */
  get values() {
    return this._values ??= new ValueCollection(this), this._values;
  }
  /** One lookup; a second only when the value read is `undefined` (a miss or a stored `undefined`). */
  get(key) {
    const store = this._store, value = store.get(requireKey(key));
    return value === void 0 && !store.has(key) && throwKeyNotFound(key), value;
  }
  /** The indexer write: inserts a new key (invalidating enumerations) or overwrites. */
  set(key, value) {
    this._store.set(requireKey(key), value) && this._bump();
  }
  /** `dict[k] op= …` (closure form): `KeyNotFoundException` on a miss; returns the new value. */
  update(key, f) {
    const next = f(this.get(key));
    return this.set(key, next), next;
  }
  /** `dict[k]++` whose value is used: like {@link update}, returning the old value. */
  updateReturningOld(key, f) {
    const old = this.get(key);
    return this.set(key, f(old)), old;
  }
  add(key, value) {
    this.tryAdd(key, value) || throwDuplicateKey(key);
  }
  tryAdd(key, value) {
    const store = this._store;
    return store.has(requireKey(key)) ? !1 : (store.set(key, value), this._bump(), !0);
  }
  remove(key) {
    return this._store.delete(requireKey(key));
  }
  clear() {
    this._store.clear();
  }
  containsKey(key) {
    return this._store.has(requireKey(key));
  }
  containsValue(value) {
    for (const stored of this._store.values())
      if (elementEquals(stored, value))
        return !0;
    return !1;
  }
  /** `TryGetValue(key, out value)`: `missingValue` is what C# stores on a miss. */
  tryGetValue(key, missingValue) {
    const store = this._store, value = store.get(requireKey(key));
    return value !== void 0 || store.has(key) ? [!0, value] : [!1, missingValue];
  }
  getValueOrDefault(key, defaultValue = null) {
    return this.tryGetValue(key, defaultValue)[1];
  }
  /** An interop copy as a native `Map`. */
  toMap() {
    return new Map(this._store);
  }
  /** Initializer entries after a capacity / copy / comparer constructor: add semantics, chainable. */
  initAdd(entries) {
    for (const [key, value] of entries)
      this.add(key, value);
    return this;
  }
  /** `{ [k] = v }` entries after such a constructor: set semantics, chainable. */
  initAssign(entries) {
    for (const [key, value] of entries)
      this.set(key, value);
    return this;
  }
  /** `String(key)` → value, as `JSON.stringify` writes an object. */
  toJSON() {
    const result = {};
    for (const [key, value] of this._store)
      result[String(key)] = value;
    return result;
  }
  toString() {
    return collectionTypeName("System.Collections.Generic.Dictionary`2", ["TKey", "TValue"], this.$typeArguments$Dictionary);
  }
  /** `[key, value]` in insertion order; a fresh tuple per step. */
  [Symbol.iterator]() {
    return new DictionaryIterator(this);
  }
  _bump() {
    this._version++;
  }
}
class DictionaryIterator {
  _dictionary;
  _expectedVersion;
  _entries;
  constructor(dictionary) {
    this._dictionary = dictionary, this._expectedVersion = dictionary._version, this._entries = dictionary._store[Symbol.iterator]();
  }
  next() {
    return this._dictionary._version !== this._expectedVersion && throwModified(), this._entries.next();
  }
  [Symbol.iterator]() {
    return this;
  }
}
export {
  Dictionary
};
