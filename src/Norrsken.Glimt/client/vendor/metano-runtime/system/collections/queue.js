import { closeCollectionFor } from "./close-collection.js";
import { collectionTypeName } from "./collection-type-name.js";
import { copyInto } from "./copy-to.js";
import { elementEquals } from "./default-comparer.js";
import { throwArgumentNull, throwEmptyQueue, throwModified, throwNegative } from "./throw-helpers.js";
const MINIMUM_COMPACTION = 32;
let Queue$rt;
class Queue {
  constructor(items, typeArguments) {
    const initial = items == null ? [] : Array.from(items);
    Object.defineProperty(this, "_items", { value: initial }), Object.defineProperty(this, "_head", { value: 0, writable: !0 }), Object.defineProperty(this, "_version", { value: 0, writable: !0 }), Object.defineProperty(this, "$typeArguments$Queue", { value: typeArguments ?? void 0 });
  }
  /** `new Queue<T>(collection)`: enqueues in order. */
  static from(items, typeArguments) {
    return items == null && throwArgumentNull("collection"), new Queue(items, typeArguments);
  }
  static withCapacity(capacity, typeArguments) {
    return capacity < 0 && throwNegative("capacity"), new Queue(null, typeArguments);
  }
  /** The runtime type descriptor of the open `Queue<T>`: a data literal, built on first read. */
  static get $runtimeType() {
    return Queue$rt ??= {
      kind: "collection",
      collection: "Queue",
      name: "Queue",
      fullName: "System.Collections.Generic.Queue",
      namespace: "System.Collections.Generic",
      ctor: Queue,
      typeArguments: [],
      variance: ["invariant"],
      interfaces: [{ collection: "IReadOnlyCollection", arguments: [0] }],
      test: (value) => value instanceof Queue,
      closeFor: (instance) => closeCollectionFor(Queue.$runtimeType, instance)
    }, Queue$rt;
  }
  get count() {
    return this._items.length - this._head;
  }
  enqueue(item) {
    this._items.push(item), this._bump();
  }
  dequeue() {
    return this._head === this._items.length && throwEmptyQueue(), this._take();
  }
  peek() {
    return this._head === this._items.length && throwEmptyQueue(), this._items[this._head];
  }
  /** `TryDequeue(out item)`: `missingValue` is what C# stores when the queue is empty. */
  tryDequeue(missingValue) {
    return this._head === this._items.length ? [!1, missingValue] : [!0, this._take()];
  }
  tryPeek(missingValue) {
    return this._head === this._items.length ? [!1, missingValue] : [!0, this._items[this._head]];
  }
  contains(item) {
    for (const queued of this)
      if (elementEquals(queued, item))
        return !0;
    return !1;
  }
  clear() {
    this._items.length = 0, this._head = 0, this._bump();
  }
  copyTo(array, arrayIndex) {
    copyInto(this.toArray(), array, arrayIndex ?? 0);
  }
  /** A detached copy, front to back (FR-055). */
  toArray() {
    return this._items.slice(this._head);
  }
  toJSON() {
    return this.toArray();
  }
  toString() {
    return collectionTypeName("System.Collections.Generic.Queue`1", ["T"], this.$typeArguments$Queue);
  }
  /** Front to back. */
  [Symbol.iterator]() {
    return new QueueIterator(this);
  }
  /** The element `offset` places behind the head. Internal. */
  _at(offset) {
    return this._items[this._head + offset];
  }
  _take() {
    const items = this._items, head = this._head, item = items[head];
    return items[head] = void 0, this._head = head + 1, this._compact(), this._bump(), item;
  }
  /** Drops the consumed prefix once it is at least half of the array (amortized O(1)). */
  _compact() {
    const items = this._items, head = this._head;
    head === items.length ? (items.length = 0, this._head = 0) : head >= MINIMUM_COMPACTION && head * 2 >= items.length && (items.splice(0, head), this._head = 0);
  }
  _bump() {
    this._version++;
  }
}
class QueueIterator {
  _queue;
  _expectedVersion;
  _offset = 0;
  constructor(queue) {
    this._queue = queue, this._expectedVersion = queue._version;
  }
  next() {
    const queue = this._queue;
    return queue._version !== this._expectedVersion && throwModified(), this._offset >= queue.count ? { done: !0, value: void 0 } : { done: !1, value: queue._at(this._offset++) };
  }
  [Symbol.iterator]() {
    return this;
  }
}
export {
  Queue
};
