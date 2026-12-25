/**
 * `System.StringComparer.Ordinal` and `OrdinalIgnoreCase` as the runtime's comparers
 * (#687): the argument a `Dictionary<string, V>`, a `HashSet<string>` or a sort takes. The
 * culture-sensitive comparers have no counterpart and stay unmapped.
 */
import { ordinalIgnoreCaseKeyOf } from "../json/ordinal-ignore-case.js";
import { elementHashCode } from "./default-comparer.js";
/* The singletons are built on first read, so importing the module runs no code (tree shaking). */
let ordinal;
let ordinalIgnoreCase;
export class StringComparer {
    ignoreCase;
    constructor(ignoreCase) {
        this.ignoreCase = ignoreCase;
    }
    /** Every code unit compared as is. */
    static get ordinal() {
        return (ordinal ??= new StringComparer(false));
    }
    /** Strings that differ only by the simple uppercase mapping of their code points are equal. */
    static get ordinalIgnoreCase() {
        return (ordinalIgnoreCase ??= new StringComparer(true));
    }
    equals(a, b) {
        return this.keyOf(a) === this.keyOf(b);
    }
    getHashCode(value) {
        return elementHashCode(this.keyOf(value));
    }
    /** `null` sorts first; the rest by UTF-16 code unit order (of the uppercased text when ignoring case). */
    compare(a, b) {
        const left = this.keyOf(a);
        const right = this.keyOf(b);
        if (left === right) {
            return 0;
        }
        if (left === null) {
            return -1;
        }
        return right === null || left > right ? 1 : -1;
    }
    keyOf(value) {
        return this.ignoreCase && value !== null ? ordinalIgnoreCaseKeyOf(value) : value;
    }
}
