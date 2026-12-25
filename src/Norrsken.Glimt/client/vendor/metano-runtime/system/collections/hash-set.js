import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyInto } from "./copy-to.js";
import { HashCore } from "./hash-core.js";
import * as algebra from "./set-algebra.js";
import { throwArgumentNull, throwModified, throwNegative } from "./throw-helpers.js";
let HashSet$rt;
class HashSet {
  constructor(items, comparer, typeArguments) {
    if (Object.defineProperty(this, "_store", { value: new HashCore(comparer) }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$HashSet", { value: typeArguments ?? void 0 }), items != null)
      for (const item of items)
        this._store.set(item, item);
  }
  /** A collection initializer or expression; duplicates collapse. */
  static of(items, comparer, typeArguments) {
    return new HashSet(items, comparer, typeArguments);
  }
  /** `new HashSet<T>(collection[, comparer])`. */
  static from(items, comparer, typeArguments) {
    return items == null && throwArgumentNull("collection"), new HashSet(items, comparer, typeArguments);
  }
  /** `new HashSet<T>(capacity[, comparer])`: the capacity is evaluated and validated once. */
  static withCapacity(capacity, comparer, typeArguments) {
    return capacity < 0 && throwNegative("capacity"), new HashSet(null, comparer, typeArguments);
  }
  /** The runtime type descriptor of the open `HashSet<T>`: a data literal, built on first read. */
  static get $runtimeType() {
    return HashSet$rt ??= {
      kind: "collection",
      collection: "HashSet",
      name: "HashSet",
      fullName: "System.Collections.Generic.HashSet",
      namespace: "System.Collections.Generic",
      ctor: HashSet,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [
        { collection: "ISet", arguments: [0] },
        { collection: "IReadOnlySet", arguments: [0] },
        { collection: "ICollection", arguments: [0] },
        { collection: "IReadOnlyCollection", arguments: [0] }
      ],
      test: (value) => value instanceof HashSet,
      closeFor: (instance) => closeCollectionFor(HashSet.$runtimeType, instance)
    }, HashSet$rt;
  }
  get count() {
    return this._store.size;
  }
  get isReadOnly() {
    return !1;
  }
  /** `true` when `item` was added; only an addition invalidates a running enumeration. */
  add(item) {
    const added = this._store.set(item, item);
    return added && this._bump(), added;
  }
  remove(item) {
    return this._store.delete(item);
  }
  contains(item) {
    return this._store.has(item);
  }
  clear() {
    this._store.clear();
  }
  /** `TryGetValue(equalValue, out actualValue)`: the stored element equal to `equalValue`. */
  tryGetValue(equalValue, missingValue) {
    return this._store.has(equalValue) ? [!0, this._store.findKey(equalValue)] : [!1, missingValue];
  }
  removeWhere(match) {
    match == null && throwArgumentNull("match");
    let removed = 0;
    for (const item of Array.from(this._store.keys()))
      match(item) && this._store.delete(item) && removed++;
    return removed;
  }
  unionWith(other) {
    for (const item of Array.from(requireOther(other)))
      this.add(item);
  }
  intersectWith(other) {
    const kept = this._distinct(requireOther(other));
    for (const item of Array.from(this._store.keys()))
      kept.contains(item) || this._store.delete(item);
  }
  exceptWith(other) {
    for (const item of Array.from(requireOther(other)))
      this._store.delete(item);
  }
  symmetricExceptWith(other) {
    if (requireOther(other) === this) {
      this.clear();
      return;
    }
    for (const item of this._distinct(other))
      this._store.delete(item) || this.add(item);
  }
  isSubsetOf(other) {
    return algebra.isSubsetOf(this, other, (items) => this._distinct(items));
  }
  isSupersetOf(other) {
    return algebra.isSupersetOf(this, other);
  }
  isProperSubsetOf(other) {
    return algebra.isProperSubsetOf(this, other, (items) => this._distinct(items));
  }
  isProperSupersetOf(other) {
    return algebra.isProperSupersetOf(this, other, (items) => this._distinct(items));
  }
  overlaps(other) {
    return algebra.overlaps(this, other);
  }
  setEquals(other) {
    return algebra.setEquals(this, other, (items) => this._distinct(items));
  }
  copyTo(array, arrayIndex) {
    copyInto(this.toArray(), array, arrayIndex ?? 0);
  }
  /** A detached copy, in enumeration order (FR-055). */
  toArray() {
    return Array.from(this._store.keys());
  }
  /** Initializer elements after a capacity / copy / comparer constructor, chainable. */
  initAdd(items) {
    for (const item of items)
      this.add(item);
    return this;
  }
  toJSON() {
    return this.toArray();
  }
  toString() {
    return collectionTypeName("System.Collections.Generic.HashSet`1", ["T"], this.$typeArguments$HashSet);
  }
  [Symbol.iterator]() {
    return new HashSetIterator(this);
  }
  /** `items` as a set with this set's comparer, deduplicated by its rule. */
  _distinct(items) {
    return items instanceof HashSet && items._store.comparer === this._store.comparer ? items : new HashSet(items, this._store.comparer);
  }
  _bump() {
    this._version++;
  }
}
class HashSetIterator {
  _set;
  _expectedVersion;
  _keys;
  constructor(set) {
    this._set = set, this._expectedVersion = set._version, this._keys = set._store.keys();
  }
  next() {
    return this._set._version !== this._expectedVersion && throwModified(), this._keys.next();
  }
  [Symbol.iterator]() {
    return this;
  }
}
function requireOther(other) {
  return other == null && throwArgumentNull("other"), other;
}
export {
  HashSet
};
