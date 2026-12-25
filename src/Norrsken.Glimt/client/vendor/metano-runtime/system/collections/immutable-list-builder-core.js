import { elementEquals } from "./default-comparer.js";
import { List } from "./list.js";
import { throwArgumentOutOfRange } from "./throw-helpers.js";
/**
 * The one implementation behind `ImmutableList<T>.Builder` and
 * `ImmutableArray<T>.Builder` (spec 011 FR-054, W4-66): a small mutable class
 * over its own `List` (composition: `instanceof List` is `false`, as
 * `builder is List<T>` in .NET). Every mutating call reports itself through
 * `modified()`, a no-op included, except `remove` of an absent element (as
 * .NET 10's list builder); each subclass decides what that means for its
 * enumeration and how its indexer reports a bad index. `removeAt` / `insert`
 * check with .NET's default `ArgumentOutOfRangeException` text, not `List`'s.
 * Internal.
 */
export class ImmutableListBuilderCore {
    /** Defines `_list`, a copy of `source`; each subclass then defines its own fields. */
    constructor(source) {
        Object.defineProperty(this, "_list", { value: List.from(source ?? []) });
    }
    get count() {
        return this._list.count;
    }
    get length() {
        return this._list.count;
    }
    get isReadOnly() {
        return false;
    }
    get(index) {
        this.checkItemIndex(index);
        return this._list.get(index);
    }
    set(index, value) {
        this.checkItemIndex(index);
        this._list.set(index, value);
        this.modified();
    }
    update(index, f) {
        const value = f(this.get(index));
        this.set(index, value);
        return value;
    }
    updateReturningOld(index, f) {
        const current = this.get(index);
        this.set(index, f(current));
        return current;
    }
    fromEnd(n) {
        return this.get(this.count - n);
    }
    add(item) {
        this._list.add(item);
        this.modified();
    }
    addRange(items) {
        this._list.addRange(items);
        this.modified();
    }
    insert(index, item) {
        this.checkInsertIndex(index);
        this._list.insert(index, item);
        this.modified();
    }
    insertRange(index, items) {
        this.checkInsertIndex(index);
        this._list.insertRange(index, items);
        this.modified();
    }
    /** The one mutating call that records nothing when it changes nothing (.NET 10). */
    remove(item) {
        const removed = this._list.remove(item);
        if (removed) {
            this.modified();
        }
        return removed;
    }
    removeAt(index) {
        if (index >>> 0 >= this.count) {
            throwArgumentOutOfRange("index");
        }
        this._list.removeAt(index);
        this.modified();
    }
    removeAll(match) {
        const removed = this._list.removeAll(match);
        this.modified();
        return removed;
    }
    clear() {
        this._list.clear();
        this.modified();
    }
    contains(item) {
        return this._list.contains(item);
    }
    /** `IndexOf(item[, startIndex[, count]])`: the first match in `[startIndex, startIndex + count)`. */
    indexOf(item, startIndex, count) {
        const [start, length] = this.forwardRange(startIndex, count);
        for (let position = start; position < start + length; position++) {
            if (elementEquals(this._list.get(position), item)) {
                return position;
            }
        }
        return -1;
    }
    /** `LastIndexOf(item[, startIndex[, count]])`: the last match in the `count` elements ending at `startIndex`. */
    lastIndexOf(item, startIndex, count) {
        const range = this.backwardRange(startIndex, count);
        if (range === null) {
            return -1;
        }
        const [start, length] = range;
        for (let position = start; position > start - length; position--) {
            if (elementEquals(this._list.get(position), item)) {
                return position;
            }
        }
        return -1;
    }
    sort(comparison) {
        this._list.sort(comparison);
        this.modified();
    }
    reverse() {
        this._list.reverse();
        this.modified();
    }
    copyTo(array, arrayIndex = 0) {
        this._list.copyTo(array, arrayIndex);
    }
    /** Detached shallow copy (FR-055). */
    toArray() {
        return this._list.toArray();
    }
    /** Zero-copy live read-only view over the builder's backing array (FR-056). */
    asReadOnlyJsArray() {
        return this._list.asReadOnlyJsArray();
    }
    toJSON() {
        return this._list.toArray();
    }
    checkInsertIndex(index) {
        if (index < 0 || index > this.count) {
            throwArgumentOutOfRange("index");
        }
    }
}
