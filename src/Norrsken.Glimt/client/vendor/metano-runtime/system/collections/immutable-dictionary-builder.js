import { BuilderIterator } from "./builder-iterator.js";
import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { defaultEqualityComparerFor } from "./default-comparer.js";
import { Dictionary } from "./dictionary.js";
import { ImmutableDictionary } from "./immutable-dictionary.js";
import { ImmutableHashStorage } from "./immutable-storage.js";
import { throwImmutableDuplicateKey } from "./throw-helpers.js";
let ImmutableDictionaryBuilder$rt;
class ImmutableDictionaryBuilder {
  /**
   * `ToBuilder()` / `CreateBuilder<K, V>([keyComparer[, valueComparer]])`: a
   * copy of `source`, whose comparers and type arguments it keeps when `source`
   * is an `ImmutableDictionary` and no comparer is given.
   */
  constructor(source, keyComparer, valueComparer, typeArguments) {
    const immutable = source instanceof ImmutableDictionary ? source : void 0, dictionary = new Dictionary(null, keyComparer ?? immutable?._storage.comparer ?? null);
    for (const [key, value] of source ?? [])
      dictionary.set(key, value);
    Object.defineProperty(this, "_dictionary", { value: dictionary }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "_valueComparer", {
      value: valueComparer ?? immutable?._valueComparer ?? null
    }), Object.defineProperty(this, "$typeArguments$ImmutableDictionaryBuilder", {
      value: typeArguments ?? immutable?.$typeArguments$ImmutableDictionary
    });
  }
  static get $runtimeType() {
    return ImmutableDictionaryBuilder$rt ??= {
      kind: "collection",
      collection: "ImmutableDictionaryBuilder",
      name: "ImmutableDictionary.Builder",
      fullName: "System.Collections.Immutable.ImmutableDictionary.Builder",
      namespace: "System.Collections.Immutable",
      ctor: ImmutableDictionaryBuilder,
      typeArguments: [],
      variance: ["invariant", "invariant"],
      interfaces: [
        { collection: "IDictionary", arguments: [0, 1] },
        { collection: "IReadOnlyDictionary", arguments: [0, 1] },
        { collection: "ICollection", arguments: null },
        { collection: "IReadOnlyCollection", arguments: null }
      ],
      test: (value) => value instanceof ImmutableDictionaryBuilder,
      closeFor: (instance) => closeCollectionFor(ImmutableDictionaryBuilder.$runtimeType, instance)
    }, ImmutableDictionaryBuilder$rt;
  }
  get count() {
    return this._dictionary.count;
  }
  get isReadOnly() {
    return !1;
  }
  get keyComparer() {
    return this._dictionary._store.comparer ?? defaultEqualityComparerFor();
  }
  get valueComparer() {
    return this._valueComparer ?? defaultEqualityComparerFor();
  }
  get keys() {
    return this._dictionary.keys;
  }
  get values() {
    return this._dictionary.values;
  }
  get(key) {
    return this._dictionary.get(key);
  }
  set(key, value) {
    this._dictionary.set(key, value), this.modified();
  }
  update(key, f) {
    const value = f(this.get(key));
    return this.set(key, value), value;
  }
  updateReturningOld(key, f) {
    const current = this.get(key);
    return this.set(key, f(current)), current;
  }
  /** A present key holding a value equal by the value comparer is a no-op; a different value throws, as `ImmutableDictionary.add`. */
  add(key, value) {
    const [found, held] = this._dictionary.tryGetValue(key, void 0);
    found ? this.valueComparer.equals(held, value) || throwImmutableDuplicateKey(key) : this._dictionary.add(key, value), this.modified();
  }
  remove(key) {
    const removed = this._dictionary.remove(key);
    return this.modified(), removed;
  }
  clear() {
    this._dictionary.clear(), this.modified();
  }
  containsKey(key) {
    return this._dictionary.containsKey(key);
  }
  containsValue(value) {
    return this._dictionary.containsValue(value);
  }
  tryGetValue(key, missingValue) {
    return this._dictionary.tryGetValue(key, missingValue);
  }
  getValueOrDefault(key, defaultValue) {
    return this._dictionary.getValueOrDefault(key, defaultValue);
  }
  toJSON() {
    return this._dictionary.toJSON();
  }
  /** .NET's ``System.Collections.Immutable.ImmutableDictionary`2+Builder[TKey,TValue]`` text. */
  toString() {
    return collectionTypeName("System.Collections.Immutable.ImmutableDictionary`2+Builder", ["TKey", "TValue"], this.$typeArguments$ImmutableDictionaryBuilder);
  }
  [Symbol.iterator]() {
    return new BuilderIterator(this, this._dictionary[Symbol.iterator]());
  }
  /** Bumps the version on every mutating call, a no-op included (.NET 10). */
  modified() {
    this._version++;
  }
}
function toImmutableDictionary(source, typeArguments) {
  if (!(source instanceof ImmutableDictionaryBuilder))
    return ImmutableDictionary.from(source, null, null, typeArguments);
  const builder = source;
  return builder.count === 0 ? new ImmutableDictionary(new ImmutableHashStorage(builder._dictionary._store.comparer), 0, builder._valueComparer, typeArguments ?? builder.$typeArguments$ImmutableDictionaryBuilder) : ImmutableDictionary.from([...builder._dictionary], builder._dictionary._store.comparer, builder._valueComparer, typeArguments ?? builder.$typeArguments$ImmutableDictionaryBuilder);
}
export {
  ImmutableDictionaryBuilder,
  toImmutableDictionary
};
