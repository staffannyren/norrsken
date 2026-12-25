import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyIntoSorted } from "./copy-to.js";
import { comparisonOf, defaultComparerFor } from "./default-comparer.js";
import { predecessor, RedBlackTree, successor } from "./red-black-tree.js";
import * as setAlgebra from "./set-algebra.js";
import { throwArgumentNull, throwEnumeratorModified, throwArgumentOutOfRange, throwViewBoundsInverted } from "./throw-helpers.js";
const UNBOUNDED = { bounded: !1 };
let SortedSet$rt;
class SortedSet {
  constructor(items, comparer, typeArguments) {
    const ownComparer = comparer ?? null;
    if (Object.defineProperty(this, "_tree", {
      value: new RedBlackTree(comparisonOf(ownComparer)),
      writable: !0
    }), Object.defineProperty(this, "_owner", { value: this, writable: !0 }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "_comparer", { value: ownComparer }), Object.defineProperty(this, "_bounds", { value: UNBOUNDED, writable: !0 }), Object.defineProperty(this, "$typeArguments$SortedSet", { value: typeArguments ?? void 0 }), items != null)
      for (const item of items)
        this._tree.insert(item, void 0);
  }
  /** `new SortedSet<T>(collection[, comparer])`: a copy; `ArgumentNullException` (`collection`) for `null`. */
  static from(items, comparer, typeArguments) {
    return items == null && throwArgumentNull("collection"), new SortedSet(items, comparer, typeArguments);
  }
  /** Collection initializers and expressions: duplicates are ignored. */
  static of(items, comparer, typeArguments) {
    return new SortedSet(items, comparer, typeArguments);
  }
  static get $runtimeType() {
    return SortedSet$rt ??= {
      kind: "collection",
      collection: "SortedSet",
      name: "SortedSet",
      fullName: "System.Collections.Generic.SortedSet",
      namespace: "System.Collections.Generic",
      ctor: SortedSet,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [
        { collection: "ISet", arguments: [0] },
        { collection: "ICollection", arguments: [0] },
        { collection: "IReadOnlySet", arguments: [0] },
        { collection: "IReadOnlyCollection", arguments: [0] }
      ],
      test: (value) => value instanceof SortedSet,
      closeFor: (instance) => closeCollectionFor(SortedSet.$runtimeType, instance)
    };
  }
  get count() {
    if (!this._bounds.bounded)
      return this._tree.count;
    let count = 0;
    for (let node = this.firstNode(); node !== null; node = this.nextNode(node))
      count++;
    return count;
  }
  get isReadOnly() {
    return !1;
  }
  /** The argument comparer, or `defaultComparer` (`Comparer<T>.Default`). */
  get comparer() {
    return this._comparer ?? defaultComparerFor();
  }
  /** `Min`: the smallest element, or the caller's `default(T)` when empty (D30). */
  minOr(defaultValue) {
    const node = this.firstNode();
    return node === null ? defaultValue : node.key;
  }
  /** `Max`: the largest element, or the caller's `default(T)` when empty (D30). */
  maxOr(defaultValue) {
    const node = this.lastNode();
    return node === null ? defaultValue : node.key;
  }
  add(item) {
    return this.inRange(item) || throwArgumentOutOfRange("item"), this.bumpVersion(), this._tree.insert(item, void 0).inserted;
  }
  /** An empty tree returns before the version bump, as .NET's `DoRemove` does. */
  remove(item) {
    return !this.inRange(item) || this._tree.count === 0 ? !1 : (this.bumpVersion(), this._tree.delete(item));
  }
  contains(item) {
    return this.inRange(item) && this._tree.find(item) !== null;
  }
  /** A set always bumps the version; a view over an empty range changes nothing, as .NET's `TreeSubSet`. */
  clear() {
    if (!this._bounds.bounded) {
      this.bumpVersion(), this._tree.clear();
      return;
    }
    const items = this.toArray();
    if (items.length !== 0) {
      this.bumpVersion();
      for (const item of items)
        this._tree.delete(item);
    }
  }
  /** The number of elements removed; bumps the version only when one is. */
  removeWhere(match) {
    typeof match != "function" && throwArgumentNull("match");
    const matches = this.toArray().filter((item) => match(item));
    for (const item of matches)
      this.remove(item);
    return matches.length;
  }
  /** `TryGetValue`: the stored element equal to `equalValue`, else the caller's `default(T)` (D30). */
  tryGetValue(equalValue, defaultValue) {
    const node = this.inRange(equalValue) ? this._tree.find(equalValue) : null;
    return node === null ? [!1, defaultValue] : [!0, node.key];
  }
  /** The elements in descending order; the enumeration is version-checked. */
  reverse() {
    return { [Symbol.iterator]: () => new SortedSetIterator(this, this.lastNode(), !1) };
  }
  /** A live view of the elements in `[lowerValue, upperValue]`, sharing this set's tree and version. */
  getViewBetween(lowerValue, upperValue) {
    const bounds = this._bounds;
    bounds.bounded && this.compareItems(bounds.lower, lowerValue) > 0 && throwArgumentOutOfRange("lowerValue"), bounds.bounded && this.compareItems(bounds.upper, upperValue) < 0 && throwArgumentOutOfRange("upperValue"), this.compareItems(lowerValue, upperValue) > 0 && throwViewBoundsInverted();
    const view = new SortedSet(null, this._comparer, this.$typeArguments$SortedSet);
    return view.assignView(this._tree, this._owner, lowerValue, upperValue), view;
  }
  unionWith(other) {
    for (const item of argumentOther(other))
      this.contains(item) || this.add(item);
  }
  /** Bumps whenever a non-empty set intersects another sequence (.NET rebuilds it); with itself it changes nothing. */
  intersectWith(other) {
    const items = argumentOther(other);
    if (items === this || this.count === 0)
      return;
    const kept = this.distinct(items), removed = this.toArray().filter((item) => !kept.contains(item));
    this.bumpVersion();
    for (const item of removed)
      this._tree.delete(item);
  }
  exceptWith(other) {
    const items = argumentOther(other);
    if (items === this) {
      this.clear();
      return;
    }
    for (const item of items)
      this.contains(item) && this.remove(item);
  }
  symmetricExceptWith(other) {
    const items = argumentOther(other);
    if (items === this) {
      this.clear();
      return;
    }
    for (const item of this.distinct(items))
      this.contains(item) ? this.remove(item) : this.add(item);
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
  copyTo(array, arrayIndex = 0) {
    copyIntoSorted(this.toArray(), array, arrayIndex);
  }
  /** A detached copy in ascending order. */
  toArray() {
    const items = [];
    for (let node = this.firstNode(); node !== null; node = this.nextNode(node))
      items.push(node.key);
    return items;
  }
  toJSON() {
    return this.toArray();
  }
  /** .NET's ``System.Collections.Generic.SortedSet`1[T]`` text. */
  toString() {
    return collectionTypeName("System.Collections.Generic.SortedSet`1", ["T"], this.$typeArguments$SortedSet);
  }
  [Symbol.iterator]() {
    return new SortedSetIterator(this, this.firstNode(), !0);
  }
  /** @internal The first node in this set's range. */
  firstNode() {
    const bounds = this._bounds, node = bounds.bounded ? this._tree.ceiling(bounds.lower) : this._tree.first();
    return node !== null && this.belowUpper(node.key) ? node : null;
  }
  /** @internal The last node in this set's range. */
  lastNode() {
    const bounds = this._bounds, node = bounds.bounded ? this._tree.floor(bounds.upper) : this._tree.last();
    return node !== null && this.aboveLower(node.key) ? node : null;
  }
  /** @internal The in-order successor of `node` inside this set's range. */
  nextNode(node) {
    const next = successor(node);
    return next !== null && this.belowUpper(next.key) ? next : null;
  }
  /** @internal The in-order predecessor of `node` inside this set's range. */
  previousNode(node) {
    const previous = predecessor(node);
    return previous !== null && this.aboveLower(previous.key) ? previous : null;
  }
  /** Turns a set fresh from the constructor into a view of `tree` (one hidden class for both). */
  assignView(tree, owner, lower, upper) {
    Object.defineProperty(this, "_tree", { value: tree }), Object.defineProperty(this, "_owner", { value: owner }), Object.defineProperty(this, "_bounds", { value: { bounded: !0, lower, upper } });
  }
  bumpVersion() {
    this._owner._version++;
  }
  compareItems(x, y) {
    return this._tree.compare(x, y);
  }
  inRange(item) {
    return this.aboveLower(item) && this.belowUpper(item);
  }
  aboveLower(item) {
    const bounds = this._bounds;
    return !bounds.bounded || this.compareItems(item, bounds.lower) >= 0;
  }
  belowUpper(item) {
    const bounds = this._bounds;
    return !bounds.bounded || this.compareItems(item, bounds.upper) <= 0;
  }
  /** `other` as a set with this set's comparer, so it is deduplicated by this set's rule. */
  distinct(items) {
    return items instanceof SortedSet && items._comparer === this._comparer ? items : new SortedSet(items, this._comparer);
  }
}
class SortedSetIterator {
  _set;
  _expectedVersion;
  _forward;
  _node;
  constructor(set, start, forward) {
    this._set = set, this._expectedVersion = set._owner._version, this._forward = forward, this._node = start;
  }
  next() {
    this._set._owner._version !== this._expectedVersion && throwEnumeratorModified();
    const current = this._node;
    return current === null ? { done: !0, value: void 0 } : (this._node = this._forward ? this._set.nextNode(current) : this._set.previousNode(current), { done: !1, value: current.key });
  }
}
function argumentOther(other) {
  return other == null && throwArgumentNull("other"), other;
}
export {
  SortedSet
};
