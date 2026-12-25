import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyInto } from "./copy-to.js";
import { isIdentityComparable, sortInPlace } from "./array-helpers.js";
import { comparisonOf, elementEquals } from "./default-comparer.js";
import { binarySearch } from "./sorted-array.js";
import { throwArgumentNull, throwCompareFailed, throwFixedSize, throwIndexAtMostCount, throwInsertOOR, throwInvalidRange, throwModified, throwNegative, throwOOR, throwReadOnly } from "./throw-helpers.js";
let adopting, List$rt;
class List {
  constructor(items, typeArguments) {
    const adopted = adopting;
    adopting = void 0;
    const storage = adopted ?? (items == null ? [] : Array.from(items));
    Object.defineProperty(this, "_items", { value: storage }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$List", { value: typeArguments ?? void 0 });
  }
  /** A collection initializer or expression: the list takes `items` as its storage. */
  static of(items, typeArguments) {
    return adopting = items, new List(null, typeArguments);
  }
  /** `new List<T>(collection)`: a copy. */
  static from(items, typeArguments) {
    return items == null && throwArgumentNull("collection"), new List(items, typeArguments);
  }
  /** `new List<T>(capacity)`: the capacity is a hint, evaluated and validated once. */
  static withCapacity(capacity, typeArguments) {
    return capacity < 0 && throwNegative("capacity"), new List(null, typeArguments);
  }
  /**
   * A list over `array` itself (zero copy). `fixedSize` gives an array's `IList<T>`
   * behaviour: size changes throw `NotSupportedException`, writes go through.
   */
  static adopt(array, options, typeArguments) {
    return adopting = array, options?.fixedSize === !0 ? new FixedSizeList(null, typeArguments) : new List(null, typeArguments);
  }
  /** The runtime type descriptor of the open `List<T>`: a data literal, built on first read. */
  static get $runtimeType() {
    return List$rt ??= {
      kind: "collection",
      collection: "List",
      name: "List",
      fullName: "System.Collections.Generic.List",
      namespace: "System.Collections.Generic",
      ctor: List,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [
        { collection: "IList", arguments: [0] },
        { collection: "ICollection", arguments: [0] },
        { collection: "IReadOnlyList", arguments: [0] },
        { collection: "IReadOnlyCollection", arguments: [0] }
      ],
      test: (value) => value instanceof List,
      closeFor: (instance) => closeCollectionFor(List$rt, instance)
    }, List$rt;
  }
  get count() {
    return this._items.length;
  }
  get length() {
    return this._items.length;
  }
  get isReadOnly() {
    return !1;
  }
  get isFixedSize() {
    return !1;
  }
  get(index) {
    const items = this._items;
    return index >>> 0 >= items.length && throwOOR(), items[index];
  }
  set(index, value) {
    const items = this._items;
    index >>> 0 >= items.length && throwOOR(), items[index] = value, this._version++;
  }
  /** `list[i] op= …` (closure form): reads, applies `f`, writes; returns the new value. */
  update(index, f) {
    const next = f(this.get(index));
    return this.set(index, next), next;
  }
  /** `list[i]++` whose value is used: like {@link update}, returning the old value. */
  updateReturningOld(index, f) {
    const old = this.get(index);
    return this.set(index, f(old)), old;
  }
  /** `list[^n]`. */
  fromEnd(n) {
    return this.get(this._items.length - n);
  }
  /** `list[start..end]`: a new list, with absolute indices (no negative JS semantics). */
  slice(start, end) {
    return this.getRange(start, (end ?? this._items.length) - start);
  }
  getRange(index, count) {
    return checkRange(this._items.length, index, count), List.of(this._items.slice(index, index + count), this.$typeArguments$List);
  }
  add(item) {
    this._items.push(item), this._version++;
  }
  /** Appends a snapshot of `items` (so `addRange(this)` doubles the list, as on .NET). */
  addRange(items) {
    this.insertRange(this._items.length, items);
  }
  insert(index, item) {
    const items = this._items;
    index >>> 0 > items.length && throwInsertOOR(), items.splice(index, 0, item), this._bump();
  }
  insertRange(index, items) {
    items == null && throwArgumentNull("collection");
    const storage = this._items;
    index >>> 0 > storage.length && throwIndexAtMostCount();
    const added = Array.from(items);
    added.length !== 0 && (insertAll(storage, index, added), this._bump());
  }
  remove(item) {
    const index = this.indexOf(item);
    return index < 0 ? !1 : (this._items.splice(index, 1), this._bump(), !0);
  }
  removeAt(index) {
    const items = this._items;
    index >>> 0 >= items.length && throwOOR(), items.splice(index, 1), this._bump();
  }
  removeRange(index, count) {
    checkRange(this._items.length, index, count), count > 0 && (this._items.splice(index, count), this._bump());
  }
  removeAll(match) {
    requireDelegate(match, "match");
    const items = this._items;
    let kept = 0;
    for (let read = 0; read < items.length; read++) {
      const item = items[read];
      match(item) || (items[kept++] = item);
    }
    const removed = items.length - kept;
    return removed > 0 && (items.length = kept, this._bump()), removed;
  }
  clear() {
    this._items.length = 0, this._bump();
  }
  contains(item) {
    return this.indexOf(item) >= 0;
  }
  indexOf(item, index) {
    const items = this._items, start = index ?? 0;
    if (start >>> 0 > items.length && throwIndexAtMostCount(), isIdentityComparable(item))
      return items.indexOf(item, start);
    for (let position = start; position < items.length; position++)
      if (elementEquals(items[position], item))
        return position;
    return -1;
  }
  lastIndexOf(item) {
    const items = this._items;
    if (isIdentityComparable(item))
      return items.lastIndexOf(item);
    for (let position = items.length - 1; position >= 0; position--)
      if (elementEquals(items[position], item))
        return position;
    return -1;
  }
  find(match, defaultValue = null) {
    const index = this.findIndex(match);
    return index < 0 ? defaultValue : this._items[index];
  }
  findIndex(match) {
    return requireDelegate(match, "match"), this._items.findIndex((item) => match(item));
  }
  findLast(match, defaultValue = null) {
    const index = this.findLastIndex(match);
    return index < 0 ? defaultValue : this._items[index];
  }
  findLastIndex(match) {
    requireDelegate(match, "match");
    const items = this._items;
    for (let position = items.length - 1; position >= 0; position--)
      if (match(items[position]))
        return position;
    return -1;
  }
  findAll(match) {
    return requireDelegate(match, "match"), List.of(this._items.filter((item) => match(item)), this.$typeArguments$List);
  }
  exists(match) {
    return this.findIndex(match) >= 0;
  }
  trueForAll(match) {
    return requireDelegate(match, "match"), this._items.every((item) => match(item));
  }
  /** `ForEach`: a change made by `action` stops the walk with `InvalidOperationException`. */
  forEach(action) {
    requireDelegate(action, "action");
    const items = this._items, version = this._version;
    for (let index = 0; index < items.length && this._version === version; index++)
      action(items[index]);
    this._version !== version && throwModified();
  }
  convertAll(converter) {
    return requireDelegate(converter, "converter"), List.of(this._items.map((item) => converter(item)));
  }
  /** The index of `item` in the sorted list, or the bitwise complement of its insertion point. */
  binarySearch(item, comparison) {
    const items = this._items;
    try {
      return binarySearch(items, 0, items.length, item, comparisonOf(comparison));
    } catch (error) {
      return throwCompareFailed(error);
    }
  }
  /** In place, stable; `Comparer<T>.Default` without an argument. */
  sort(comparison) {
    const items = this._items;
    items.length > 1 && sortInPlace(items, comparison), this._bump();
  }
  reverse() {
    this._items.reverse(), this._bump();
  }
  copyTo(array, arrayIndex) {
    copyInto(this._items, array, arrayIndex ?? 0);
  }
  /** `ToArray()`: a detached shallow copy (FR-055). */
  toArray() {
    return this._items.slice();
  }
  /** The backing array itself (FR-056). */
  asJsArray() {
    return this._items;
  }
  /** The backing array itself, typed read-only (FR-056). */
  asReadOnlyJsArray() {
    return this._items;
  }
  /** The backing array itself, typed as a length-keeping view (FR-056). */
  asSpan() {
    return this._items;
  }
  /** The backing array itself, typed read-only (FR-056). */
  asReadOnlySpan() {
    return this._items;
  }
  /** Initializer elements after a capacity / copy constructor: add semantics, chainable. */
  initAdd(items) {
    for (const item of items)
      this.add(item);
    return this;
  }
  toJSON() {
    return this._items.slice();
  }
  toString() {
    return collectionTypeName("System.Collections.Generic.List`1", ["T"], this.$typeArguments$List);
  }
  [Symbol.iterator]() {
    return new ListIterator(this);
  }
  /** Bumps the enumeration version (FR-058: removed with the checks). */
  _bump() {
    this._version++;
  }
}
class FixedSizeList extends List {
  static get $runtimeType() {
    return List.$runtimeType;
  }
  get isReadOnly() {
    return !0;
  }
  get isFixedSize() {
    return !0;
  }
  set(index, value) {
    const items = this._items;
    index >>> 0 >= items.length && throwOOR(), items[index] = value;
  }
  add(_item) {
    throwFixedSize();
  }
  insert(_index, _item) {
    throwFixedSize();
  }
  insertRange(_index, _items) {
    throwFixedSize();
  }
  remove(_item) {
    return throwFixedSize();
  }
  removeAt(_index) {
    throwFixedSize();
  }
  removeRange(_index, _count) {
    throwFixedSize();
  }
  removeAll(_match) {
    return throwFixedSize();
  }
  clear() {
    throwReadOnly();
  }
  _bump() {
  }
}
class ListIterator {
  _list;
  _expectedVersion;
  _length;
  _index = 0;
  constructor(list) {
    this._list = list, this._expectedVersion = list._version, this._length = list._items.length;
  }
  next() {
    const list = this._list, items = list._items;
    return (list._version !== this._expectedVersion || items.length !== this._length) && throwModified(), this._index >= this._length ? { done: !0, value: void 0 } : { done: !1, value: items[this._index++] };
  }
  [Symbol.iterator]() {
    return this;
  }
}
function requireDelegate(delegate, paramName) {
  delegate == null && throwArgumentNull(paramName);
}
function checkRange(length, index, count) {
  index < 0 && throwNegative("index"), count < 0 && throwNegative("count"), length - index < count && throwInvalidRange();
}
function insertAll(storage, index, added) {
  const tail = storage.splice(index);
  for (const item of added)
    storage.push(item);
  for (const item of tail)
    storage.push(item);
}
export {
  List
};
