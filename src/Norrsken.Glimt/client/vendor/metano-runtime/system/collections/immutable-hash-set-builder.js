import { BuilderIterator } from "./builder-iterator.js";
import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { defaultEqualityComparerFor } from "./default-comparer.js";
import { HashSet } from "./hash-set.js";
import { ImmutableHashSet } from "./immutable-hash-set.js";
import { ImmutableHashStorage } from "./immutable-storage.js";
let ImmutableHashSetBuilder$rt;
class ImmutableHashSetBuilder {
  /**
   * `ToBuilder()` / `CreateBuilder<T>([comparer])`: a copy of `source`, whose
   * comparer and type arguments it keeps when `source` is an `ImmutableHashSet`
   * and no comparer is given.
   */
  constructor(source, comparer, typeArguments) {
    const immutable = source instanceof ImmutableHashSet ? source : void 0, ownComparer = comparer ?? immutable?._storage.comparer ?? null;
    Object.defineProperty(this, "_set", { value: new HashSet(source ?? null, ownComparer) }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$ImmutableHashSetBuilder", {
      value: typeArguments ?? immutable?.$typeArguments$ImmutableHashSet
    });
  }
  static get $runtimeType() {
    return ImmutableHashSetBuilder$rt ??= {
      kind: "collection",
      collection: "ImmutableHashSetBuilder",
      name: "ImmutableHashSet.Builder",
      fullName: "System.Collections.Immutable.ImmutableHashSet.Builder",
      namespace: "System.Collections.Immutable",
      ctor: ImmutableHashSetBuilder,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [
        { collection: "ISet", arguments: [0] },
        { collection: "ICollection", arguments: [0] },
        { collection: "IReadOnlyCollection", arguments: [0] }
      ],
      test: (value) => value instanceof ImmutableHashSetBuilder,
      closeFor: (instance) => closeCollectionFor(ImmutableHashSetBuilder.$runtimeType, instance)
    }, ImmutableHashSetBuilder$rt;
  }
  get count() {
    return this._set.count;
  }
  get isReadOnly() {
    return !1;
  }
  get keyComparer() {
    return this._set._store.comparer ?? defaultEqualityComparerFor();
  }
  add(item) {
    const added = this._set.add(item);
    return this.modified(), added;
  }
  remove(item) {
    const removed = this._set.remove(item);
    return this.modified(), removed;
  }
  contains(item) {
    return this._set.contains(item);
  }
  /** `TryGetValue`: the stored element equal to `equalValue`, or `equalValue` itself on a miss, as .NET's (the `default(T)` argument, D30, is not read). */
  tryGetValue(equalValue, _defaultValue) {
    const store = this._set._store;
    return store.has(equalValue) ? [!0, store.findKey(equalValue)] : [!1, equalValue];
  }
  clear() {
    this._set.clear(), this.modified();
  }
  unionWith(other) {
    this._set.unionWith(other), this.modified();
  }
  intersectWith(other) {
    this._set.intersectWith(other), this.modified();
  }
  exceptWith(other) {
    this._set.exceptWith(other), this.modified();
  }
  symmetricExceptWith(other) {
    this._set.symmetricExceptWith(other), this.modified();
  }
  isSubsetOf(other) {
    return this._set.isSubsetOf(other);
  }
  isSupersetOf(other) {
    return this._set.isSupersetOf(other);
  }
  isProperSubsetOf(other) {
    return this._set.isProperSubsetOf(other);
  }
  isProperSupersetOf(other) {
    return this._set.isProperSupersetOf(other);
  }
  overlaps(other) {
    return this._set.overlaps(other);
  }
  setEquals(other) {
    return this._set.setEquals(other);
  }
  copyTo(array, arrayIndex = 0) {
    this._set.copyTo(array, arrayIndex);
  }
  toJSON() {
    return this._set.toArray();
  }
  /** .NET's ``System.Collections.Immutable.ImmutableHashSet`1+Builder[T]`` text. */
  toString() {
    return collectionTypeName("System.Collections.Immutable.ImmutableHashSet`1+Builder", ["T"], this.$typeArguments$ImmutableHashSetBuilder);
  }
  [Symbol.iterator]() {
    return new BuilderIterator(this, this._set._store.keys());
  }
  /** Bumps the version on every mutating call, a no-op included (.NET 10). */
  modified() {
    this._version++;
  }
}
function toImmutableHashSet(source, typeArguments) {
  if (!(source instanceof ImmutableHashSetBuilder))
    return ImmutableHashSet.from(source, null, typeArguments);
  const builder = source;
  return builder.count === 0 ? new ImmutableHashSet(new ImmutableHashStorage(builder._set._store.comparer), 0, typeArguments ?? builder.$typeArguments$ImmutableHashSetBuilder) : ImmutableHashSet.from(builder._set.toArray(), builder._set._store.comparer, typeArguments ?? builder.$typeArguments$ImmutableHashSetBuilder);
}
export {
  ImmutableHashSetBuilder,
  toImmutableHashSet
};
