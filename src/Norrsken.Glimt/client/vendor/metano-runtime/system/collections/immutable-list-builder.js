import { BuilderIterator } from "./builder-iterator.js";
import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { ImmutableList } from "./immutable-list.js";
import { ImmutableListBuilderCore } from "./immutable-list-builder-core.js";
import { throwArgumentOutOfRange, throwOutsideExpectedRange } from "./throw-helpers.js";
let ImmutableListBuilder$rt;
class ImmutableListBuilder extends ImmutableListBuilderCore {
  /** `ToBuilder()` / `CreateBuilder<T>()`: a copy of `source`, whose type arguments it keeps when `source` is an `ImmutableList`. */
  constructor(source, typeArguments) {
    super(source);
    const inherited = source instanceof ImmutableList ? source.$typeArguments$ImmutableList : void 0;
    Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$ImmutableListBuilder", {
      value: typeArguments ?? inherited
    });
  }
  static get $runtimeType() {
    return ImmutableListBuilder$rt ??= {
      kind: "collection",
      collection: "ImmutableListBuilder",
      name: "ImmutableList.Builder",
      fullName: "System.Collections.Immutable.ImmutableList.Builder",
      namespace: "System.Collections.Immutable",
      ctor: ImmutableListBuilder,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [
        { collection: "IList", arguments: [0] },
        { collection: "ICollection", arguments: [0] },
        { collection: "IReadOnlyList", arguments: [0] },
        { collection: "IReadOnlyCollection", arguments: [0] }
      ],
      test: (value) => value instanceof ImmutableListBuilder,
      closeFor: (instance) => closeCollectionFor(ImmutableListBuilder.$runtimeType, instance)
    }, ImmutableListBuilder$rt;
  }
  /** .NET's ``System.Collections.Immutable.ImmutableList`1+Builder[T]`` text. */
  toString() {
    return collectionTypeName("System.Collections.Immutable.ImmutableList`1+Builder", ["T"], this.$typeArguments$ImmutableListBuilder);
  }
  [Symbol.iterator]() {
    return new BuilderIterator(this, this._list[Symbol.iterator]());
  }
  checkItemIndex(index) {
    index >>> 0 >= this.count && throwArgumentOutOfRange("index");
  }
  /** .NET's `ImmutableList` search checks: `index`, then `count` (a count past the end, or an index + count past it, included). */
  forwardRange(startIndex = 0, count = this.count - startIndex) {
    return startIndex < 0 && throwArgumentOutOfRange("index"), (count < 0 || count > this.count || startIndex + count > this.count) && throwArgumentOutOfRange("count"), [startIndex, count];
  }
  /**
   * `ImmutableList`'s backward checks, in .NET's order: `index` below 0, `count` below 0,
   * `count` past the end, an `index` past the end (nothing to find, `-1`), then a span that
   * starts before the list (a bare `ArgumentException`). `LastIndexOf(item)` and
   * `LastIndexOf(item, index)` of an empty list are `-1`.
   */
  backwardRange(startIndex, count) {
    if (count === void 0 && this.count === 0)
      return null;
    const start = startIndex ?? this.count - 1, length = count ?? start + 1;
    return start < 0 && throwArgumentOutOfRange("index"), (length < 0 || length > this.count) && throwArgumentOutOfRange("count"), start >= this.count ? null : (start - length + 1 < 0 && throwOutsideExpectedRange(), [start, length]);
  }
  modified() {
    this._version++;
  }
}
function toImmutableList(builder, typeArguments) {
  return ImmutableList.of(builder._list.toArray(), typeArguments ?? builder.$typeArguments$ImmutableListBuilder);
}
export {
  ImmutableListBuilder,
  toImmutableList
};
