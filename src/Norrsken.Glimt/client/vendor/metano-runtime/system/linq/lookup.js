import { groupingsOf } from "./grouping.js";
export class Lookup {
    constructor(buckets) {
        Object.defineProperty(this, "_buckets", { value: buckets });
    }
    /** The number of distinct keys. */
    get count() {
        return this._buckets.size;
    }
    /** The elements under `key`, in source order; an empty sequence when the key is absent. */
    get(key) {
        return this._buckets.get(key) ?? [];
    }
    contains(key) {
        return this._buckets.has(key);
    }
    [Symbol.iterator]() {
        return groupingsOf(this._buckets);
    }
}
