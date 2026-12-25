import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyInto, copyIntoSorted } from "./copy-to.js";
import { comparisonOf, defaultComparerFor, elementEquals } from "./default-comparer.js";
import { binarySearch } from "./sorted-array.js";
import { requireKey, throwArgumentNull, throwCompareFailed, throwDuplicateKey, throwEnumeratorModified, throwKeyListWrite, throwKeyNotFound, throwNegativeValue, throwOOR, throwSortedListNested } from "./throw-helpers.js";
let SortedList$rt, SortedListView$rt;
class SortedList {
  constructor(source, comparer, typeArguments) {
    const ownComparer = comparer ?? null;
    Object.defineProperty(this, "_keys", { value: [] }), Object.defineProperty(this, "_values", { value: [] }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "_comparer", { value: ownComparer }), Object.defineProperty(this, "_compare", { value: comparisonOf(ownComparer) }), Object.defineProperty(this, "_keyList", { value: void 0, writable: !0 }), Object.defineProperty(this, "_valueList", { value: void 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$SortedList", { value: typeArguments ?? void 0 }), source != null && this.copyFrom(source);
  }
  /** `new SortedList<K, V>(dictionary[, comparer])`: a copy; `ArgumentNullException` (`dictionary`) for `null`. */
  static from(source, comparer, typeArguments) {
    return source == null && throwArgumentNull("dictionary"), new SortedList(source, comparer, typeArguments);
  }
  /** `new SortedList<K, V>(capacity[, comparer])`: the capacity is validated, then dropped. */
  static withCapacity(capacity, comparer, typeArguments) {
    return capacity < 0 && throwNegativeValue("capacity", capacity), new SortedList(null, comparer, typeArguments);
  }
  /** The `{ { k, v } }` initializer: `add` semantics, a duplicate key throws. */
  static of(entries, comparer, typeArguments) {
    const list = new SortedList(null, comparer, typeArguments);
    for (const [key, value] of entries)
      list.add(key, value);
    return list;
  }
  /** The `{ [k] = v }` initializer (and JSON): indexer semantics, the last value wins. */
  static assign(entries, comparer, typeArguments) {
    const list = new SortedList(null, comparer, typeArguments);
    for (const [key, value] of entries)
      list.set(key, value);
    return list;
  }
  static get $runtimeType() {
    return SortedList$rt ??= {
      kind: "collection",
      collection: "SortedList",
      name: "SortedList",
      fullName: "System.Collections.Generic.SortedList",
      namespace: "System.Collections.Generic",
      ctor: SortedList,
      typeArguments: [],
      variance: ["invariant", "invariant"],
      interfaces: [
        { collection: "IDictionary", arguments: [0, 1] },
        { collection: "IReadOnlyDictionary", arguments: [0, 1] },
        { collection: "ICollection", arguments: null },
        { collection: "IReadOnlyCollection", arguments: null }
      ],
      test: (value) => value instanceof SortedList,
      closeFor: (instance) => closeCollectionFor(SortedList.$runtimeType, instance)
    };
  }
  get count() {
    return this._keys.length;
  }
  get isReadOnly() {
    return !1;
  }
  /** The argument comparer, or `defaultComparer` (`Comparer<K>.Default`). */
  get comparer() {
    return this._comparer ?? defaultComparerFor();
  }
  /** `Keys`: a live read-only list of the keys, in order. */
  get keys() {
    return this._keyList ??= new SortedListView(this, !0, this.viewTypeArguments(0));
  }
  /** `Values`: a live read-only list of the values, in key order. */
  get values() {
    return this._valueList ??= new SortedListView(this, !1, this.viewTypeArguments(1));
  }
  get(key) {
    const index = this.indexOfKey(key);
    return index < 0 && throwKeyNotFound(key), at(this._values, index);
  }
  set(key, value) {
    const index = this.search(requireKey(key));
    if (index >= 0) {
      this._values[index] = value, this.bumpVersion();
      return;
    }
    this.insertAt(~index, key, value);
  }
  /** `list[k] op= …`: read (`KeyNotFoundException` on a miss), apply, write; returns the new value. */
  update(key, f) {
    const value = f(this.get(key));
    return this.set(key, value), value;
  }
  /** `list[k]++` in expression position: as `update`, returning the old value. */
  updateReturningOld(key, f) {
    const current = this.get(key);
    return this.set(key, f(current)), current;
  }
  add(key, value) {
    const index = this.search(requireKey(key));
    index >= 0 && throwDuplicateKey(key, "key"), this.insertAt(~index, key, value);
  }
  remove(key) {
    const index = this.indexOfKey(key);
    return index < 0 ? !1 : (this.removeAt(index), !0);
  }
  removeAt(index) {
    this.checkIndex(index), this._keys.splice(index, 1), this._values.splice(index, 1), this.bumpVersion();
  }
  clear() {
    this._keys.length = 0, this._values.length = 0, this.bumpVersion();
  }
  containsKey(key) {
    return this.indexOfKey(key) >= 0;
  }
  containsValue(value) {
    return this.indexOfValue(value) >= 0;
  }
  /** The index of `key`, or `-1`; `ArgumentNullException` (`key`) for `null`. */
  indexOfKey(key) {
    const index = this.search(requireKey(key));
    return index >= 0 ? index : -1;
  }
  /** The first index holding `value` (by `EqualityComparer<V>.Default`), or `-1`. */
  indexOfValue(value) {
    return this._values.findIndex((candidate) => elementEquals(candidate, value));
  }
  getKeyAtIndex(index) {
    return this.checkIndex(index), at(this._keys, index);
  }
  getValueAtIndex(index) {
    return this.checkIndex(index), at(this._values, index);
  }
  setValueAtIndex(index, value) {
    this.checkIndex(index), this._values[index] = value, this.bumpVersion();
  }
  /** `TryGetValue`: the value, or the caller's `default(V)` on a miss (D30). */
  tryGetValue(key, missingValue) {
    const index = this.indexOfKey(key);
    return index < 0 ? [!1, missingValue] : [!0, at(this._values, index)];
  }
  /** `GetValueOrDefault`: the value, or the caller's default on a miss (D30). */
  getValueOrDefault(key, defaultValue) {
    const index = this.indexOfKey(key);
    return index < 0 ? defaultValue : at(this._values, index);
  }
  copyTo(array, arrayIndex = 0) {
    copyIntoSorted([...this], array, arrayIndex);
  }
  /** .NET's ``System.Collections.Generic.SortedList`2[TKey,TValue]`` text. */
  toString() {
    return collectionTypeName("System.Collections.Generic.SortedList`2", ["TKey", "TValue"], this.$typeArguments$SortedList);
  }
  /** `String(key)` → value, in key order. */
  toJSON() {
    const json = {};
    for (const [index, key] of this._keys.entries())
      json[String(key)] = at(this._values, index);
    return json;
  }
  [Symbol.iterator]() {
    return new SortedListIterator(this, (index) => [
      at(this._keys, index),
      at(this._values, index)
    ]);
  }
  /** @internal Validates an index of the sorted arrays (`ArgumentOutOfRangeException` with the actual value). */
  checkIndex(index) {
    index >>> 0 >= this._keys.length && throwOOR(index);
  }
  /**
   * .NET's binary search of `key` over the sorted keys; a comparer failure is
   * wrapped as `Array.BinarySearch` wraps it (`InvalidOperationException`,
   * `Failed to compare two elements in the array.`, the original as inner).
   */
  search(key) {
    try {
      return binarySearch(this._keys, 0, this._keys.length, key, this._compare);
    } catch (error) {
      return throwCompareFailed(error);
    }
  }
  insertAt(index, key, value) {
    this._keys.splice(index, 0, key), this._values.splice(index, 0, value), this.bumpVersion();
  }
  /** The copy constructor: sort the source by key, then reject a duplicate (by the comparer), as .NET does. */
  copyFrom(source) {
    const entries = [...source];
    try {
      entries.sort(([x], [y]) => this._compare(x, y));
    } catch (error) {
      throwCompareFailed(error);
    }
    for (const [index, [key, value]] of entries.entries()) {
      key == null && throwArgumentNull("key");
      const previous = entries[index - 1];
      previous !== void 0 && this._compare(previous[0], key) === 0 && throwDuplicateKey(key), this._keys.push(key), this._values.push(value);
    }
  }
  /** A view's `$typeArguments$SortedListView`: the list's key (0) or value (1) argument, when it carries them. */
  viewTypeArguments(position) {
    const argument = this.$typeArguments$SortedList?.[position];
    return argument === void 0 ? void 0 : [argument];
  }
  bumpVersion() {
    this._version++;
  }
}
class SortedListView {
  /** Internal: built by `SortedList.keys` / `.values` only. */
  constructor(list, isKeys, typeArguments) {
    Object.defineProperty(this, "_list", { value: list }), Object.defineProperty(this, "_isKeys", { value: isKeys }), Object.defineProperty(this, "$typeArguments$SortedListView", {
      value: typeArguments ?? void 0
    });
  }
  /** .NET's `KeyList` / `ValueList`: `IList<T>` and `ICollection<T>`, no read-only interface. */
  static get $runtimeType() {
    return SortedListView$rt ??= {
      kind: "collection",
      collection: "SortedListView",
      name: "SortedListView",
      fullName: "System.Collections.Generic.SortedListView",
      namespace: "System.Collections.Generic",
      ctor: SortedListView,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [
        { collection: "IList", arguments: [0] },
        { collection: "ICollection", arguments: [0] }
      ],
      test: (value) => value instanceof SortedListView,
      closeFor: (instance) => closeCollectionFor(SortedListView.$runtimeType, instance)
    };
  }
  get count() {
    return this._list.count;
  }
  get length() {
    return this._list.count;
  }
  get isReadOnly() {
    return !0;
  }
  get(index) {
    return this._list.checkIndex(index), at(this.items(), index);
  }
  /** `view[^n]`. */
  fromEnd(n) {
    return this.get(this.count - n);
  }
  /** Keys: the binary search (`ArgumentNullException` for `null`); values: `EqualityComparer<V>.Default`. */
  indexOf(item) {
    return this._isKeys ? this._list.indexOfKey(item) : this._list.indexOfValue(item);
  }
  contains(item) {
    return this.indexOf(item) >= 0;
  }
  /** `Array.Copy`'s checks, as .NET's `KeyList` / `ValueList.CopyTo`. */
  copyTo(array, arrayIndex = 0) {
    copyInto(this.items(), array, arrayIndex);
  }
  set(_index, _value) {
    return this._isKeys ? throwKeyListWrite() : throwSortedListNested();
  }
  add(_item) {
    return throwSortedListNested();
  }
  insert(_index, _item) {
    return throwSortedListNested();
  }
  remove(_item) {
    return throwSortedListNested();
  }
  removeAt(_index) {
    return throwSortedListNested();
  }
  clear() {
    return throwSortedListNested();
  }
  /** Detached shallow copy (FR-055). */
  toArray() {
    return this.items().slice();
  }
  /** Zero-copy live read-only view over the list's backing key/value array (FR-056). */
  asReadOnlyJsArray() {
    return this.items();
  }
  toJSON() {
    return this.toArray();
  }
  [Symbol.iterator]() {
    return new SortedListIterator(this._list, (index) => at(this.items(), index));
  }
  items() {
    return this._isKeys ? this._list._keys : this._list._values;
  }
}
class SortedListIterator {
  _list;
  _expectedVersion;
  _read;
  _index;
  constructor(list, read) {
    this._list = list, this._expectedVersion = list._version, this._read = read, this._index = 0;
  }
  next() {
    return this._list._version !== this._expectedVersion && throwEnumeratorModified(), this._index >= this._list.count ? { done: !0, value: void 0 } : { done: !1, value: this._read(this._index++) };
  }
}
function at(items, index) {
  return items[index];
}
export {
  SortedList,
  SortedListView
};
