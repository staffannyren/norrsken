import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyInto } from "./copy-to.js";
import { elementEquals } from "./default-comparer.js";
import { throwArgumentNull, throwEmptyStack, throwNegative, throwEnumeratorModified } from "./throw-helpers.js";
let Stack$rt;
class Stack {
  /** Pushes `items` in order, so the last one is the top. */
  constructor(items, typeArguments) {
    Object.defineProperty(this, "_items", {
      value: items == null ? [] : Array.from(items)
    }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$Stack", { value: typeArguments ?? void 0 });
  }
  /** `new Stack<T>(collection)`: `new Stack([1, 2, 3])` enumerates `3, 2, 1`. */
  static from(items, typeArguments) {
    return items == null && throwArgumentNull("collection"), new Stack(items, typeArguments);
  }
  static withCapacity(capacity, typeArguments) {
    return capacity < 0 && throwNegative("capacity"), new Stack(null, typeArguments);
  }
  /** The runtime type descriptor of the open `Stack<T>`: a data literal, built on first read. */
  static get $runtimeType() {
    return Stack$rt ??= {
      kind: "collection",
      collection: "Stack",
      name: "Stack",
      fullName: "System.Collections.Generic.Stack",
      namespace: "System.Collections.Generic",
      ctor: Stack,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [{ collection: "IReadOnlyCollection", arguments: [0] }],
      test: (value) => value instanceof Stack,
      closeFor: (instance) => closeCollectionFor(Stack.$runtimeType, instance)
    }, Stack$rt;
  }
  get count() {
    return this._items.length;
  }
  push(item) {
    this._items.push(item), this._bump();
  }
  pop() {
    const items = this._items;
    items.length === 0 && throwEmptyStack();
    const item = items.pop();
    return this._bump(), item;
  }
  peek() {
    const items = this._items;
    return items.length === 0 && throwEmptyStack(), items[items.length - 1];
  }
  /** `TryPop(out item)`: `missingValue` is what C# stores when the stack is empty. */
  tryPop(missingValue) {
    return this._items.length === 0 ? [!1, missingValue] : [!0, this.pop()];
  }
  tryPeek(missingValue) {
    return this._items.length === 0 ? [!1, missingValue] : [!0, this.peek()];
  }
  contains(item) {
    return this._items.some((stacked) => elementEquals(stacked, item));
  }
  clear() {
    this._items.length = 0, this._bump();
  }
  /** Copies top first, as .NET does. */
  copyTo(array, arrayIndex) {
    copyInto(this.toArray(), array, arrayIndex ?? 0);
  }
  /** A detached copy, top first (FR-055). */
  toArray() {
    return this._items.slice().reverse();
  }
  /** Top first, as System.Text.Json writes a stack. */
  toJSON() {
    return this.toArray();
  }
  toString() {
    return collectionTypeName("System.Collections.Generic.Stack`1", ["T"], this.$typeArguments$Stack);
  }
  /** Top first. */
  [Symbol.iterator]() {
    return new StackIterator(this);
  }
  _bump() {
    this._version++;
  }
}
class StackIterator {
  _stack;
  _expectedVersion;
  _position;
  constructor(stack) {
    this._stack = stack, this._expectedVersion = stack._version, this._position = stack._items.length;
  }
  next() {
    const stack = this._stack;
    return stack._version !== this._expectedVersion && throwEnumeratorModified(), this._position <= 0 ? { done: !0, value: void 0 } : { done: !1, value: stack._items[--this._position] };
  }
  [Symbol.iterator]() {
    return this;
  }
}
export {
  Stack
};
