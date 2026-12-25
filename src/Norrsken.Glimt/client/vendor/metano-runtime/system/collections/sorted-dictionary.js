import { messageValue } from "../exceptions/message-value.js";
import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyIntoSorted } from "./copy-to.js";
import { comparisonOf, defaultComparerFor, elementEquals } from "./default-comparer.js";
import { KeyCollection, ValueCollection } from "./dictionary-views.js";
import { RedBlackTree, successor } from "./red-black-tree.js";
import { requireKey, throwArgumentNull, throwDuplicateKey, throwEnumeratorModified, throwKeyNotFound } from "./throw-helpers.js";
let SortedDictionary$rt;
class SortedDictionary {
  constructor(entries, comparer, typeArguments) {
    const ownComparer = comparer ?? null;
    if (Object.defineProperty(this, "_tree", {
      value: new RedBlackTree(comparisonOf(ownComparer))
    }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "_comparer", { value: ownComparer }), Object.defineProperty(this, "_keys", { value: void 0, writable: !0 }), Object.defineProperty(this, "_values", { value: void 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$SortedDictionary", {
      value: typeArguments ?? void 0
    }), entries != null)
      for (const [key, value] of entries)
        this.add(key, value);
  }
  /** `new SortedDictionary<K, V>(dictionary[, comparer])`: a copy; `ArgumentNullException` (`dictionary`) for `null`. */
  static from(source, comparer, typeArguments) {
    return source == null && throwArgumentNull("dictionary"), new SortedDictionary(source, comparer, typeArguments);
  }
  /** The `{ { k, v } }` initializer: `add` semantics, a duplicate key throws. */
  static of(entries, comparer, typeArguments) {
    return new SortedDictionary(entries, comparer, typeArguments);
  }
  /** The `{ [k] = v }` initializer (and JSON): indexer semantics, the last value wins. */
  static assign(entries, comparer, typeArguments) {
    const dictionary = new SortedDictionary(null, comparer, typeArguments);
    for (const [key, value] of entries)
      dictionary.set(key, value);
    return dictionary;
  }
  static get $runtimeType() {
    return SortedDictionary$rt ??= {
      kind: "collection",
      collection: "SortedDictionary",
      name: "SortedDictionary",
      fullName: "System.Collections.Generic.SortedDictionary",
      namespace: "System.Collections.Generic",
      ctor: SortedDictionary,
      typeArguments: [],
      variance: ["invariant", "invariant"],
      interfaces: [
        { collection: "IDictionary", arguments: [0, 1] },
        { collection: "IReadOnlyDictionary", arguments: [0, 1] },
        { collection: "ICollection", arguments: null },
        { collection: "IReadOnlyCollection", arguments: null }
      ],
      test: (value) => value instanceof SortedDictionary,
      closeFor: (instance) => closeCollectionFor(SortedDictionary.$runtimeType, instance)
    };
  }
  get count() {
    return this._tree.count;
  }
  get isReadOnly() {
    return !1;
  }
  /** The argument comparer, or `defaultComparer` (`Comparer<K>.Default`). */
  get comparer() {
    return this._comparer ?? defaultComparerFor();
  }
  /** A live view of the keys, in key order. */
  get keys() {
    return this._keys ??= new KeyCollection(this);
  }
  /** A live view of the values, in key order. */
  get values() {
    return this._values ??= new ValueCollection(this);
  }
  get(key) {
    const node = this._tree.find(requireKey(key));
    return node === null && throwKeyNotFound(key), node.value;
  }
  set(key, value) {
    const { node, inserted } = this._tree.insert(requireKey(key), value);
    inserted || (node.value = value), this.bumpVersion();
  }
  /** `dict[k] op= …`: read (`KeyNotFoundException` on a miss), apply, write; returns the new value. */
  update(key, f) {
    const value = f(this.get(key));
    return this.set(key, value), value;
  }
  /** `dict[k]++` in expression position: as `update`, returning the old value. */
  updateReturningOld(key, f) {
    const current = this.get(key);
    return this.set(key, f(current)), current;
  }
  add(key, value) {
    const checked = requireKey(key);
    this.bumpVersion(), this._tree.insert(checked, value).inserted || throwDuplicateKey(`[${messageValue(key)}, ${messageValue(value)}]`);
  }
  /** An empty dictionary returns before the version bump, as .NET's does. */
  remove(key) {
    const checked = requireKey(key);
    return this._tree.count === 0 ? !1 : (this.bumpVersion(), this._tree.delete(checked));
  }
  clear() {
    this.bumpVersion(), this._tree.clear();
  }
  containsKey(key) {
    return this._tree.find(requireKey(key)) !== null;
  }
  containsValue(value) {
    for (let node = this._tree.first(); node !== null; node = successor(node))
      if (elementEquals(node.value, value))
        return !0;
    return !1;
  }
  /** `TryGetValue`: the value, or the caller's `default(V)` on a miss (D30). */
  tryGetValue(key, missingValue) {
    const node = this._tree.find(requireKey(key));
    return node === null ? [!1, missingValue] : [!0, node.value];
  }
  /** `GetValueOrDefault`: the value, or the caller's default on a miss (D30). */
  getValueOrDefault(key, defaultValue) {
    const node = this._tree.find(requireKey(key));
    return node === null ? defaultValue : node.value;
  }
  copyTo(array, arrayIndex = 0) {
    copyIntoSorted([...this], array, arrayIndex);
  }
  /** `String(key)` → value, in key order. */
  toJSON() {
    const json = {};
    for (let node = this._tree.first(); node !== null; node = successor(node))
      json[String(node.key)] = node.value;
    return json;
  }
  /** .NET's ``System.Collections.Generic.SortedDictionary`2[TKey,TValue]`` text. */
  toString() {
    return collectionTypeName("System.Collections.Generic.SortedDictionary`2", ["TKey", "TValue"], this.$typeArguments$SortedDictionary);
  }
  /** The `keys` / `values` views' .NET type text (``SortedDictionary`2+KeyCollection[TKey,TValue]``). */
  viewTypeName(view) {
    return collectionTypeName(`System.Collections.Generic.SortedDictionary\`2+${view}`, ["TKey", "TValue"], this.$typeArguments$SortedDictionary);
  }
  [Symbol.iterator]() {
    return new SortedDictionaryIterator(this);
  }
  bumpVersion() {
    this._version++;
  }
}
class SortedDictionaryIterator {
  _dictionary;
  _expectedVersion;
  _node;
  constructor(dictionary) {
    this._dictionary = dictionary, this._expectedVersion = dictionary._version, this._node = dictionary._tree.first();
  }
  next() {
    this._dictionary._version !== this._expectedVersion && throwEnumeratorModified();
    const current = this._node;
    return current === null ? { done: !0, value: void 0 } : (this._node = successor(current), { done: !1, value: [current.key, current.value] });
  }
}
export {
  SortedDictionary
};
