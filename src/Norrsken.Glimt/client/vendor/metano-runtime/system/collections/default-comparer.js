/**
 * `EqualityComparer<T>.Default` and `Comparer<T>.Default` for the runtime
 * collections (spec 011 D18, D30; contracts/runtime-collections.md § Equality
 * and comparison).
 */
import { defaultEquals } from "../equality.js";
import { throwNotComparable } from "./throw-helpers.js";
/**
 * `EqualityComparer<T>.Default` for collection elements and keys: the runtime's
 * `defaultEquals`, except that an array compares by reference, as .NET compares an
 * array element (a tuple-typed collection keeps `MS0001`, so an array element is a C#
 * array).
 */
export function elementEquals(a, b) {
    if (Array.isArray(a) || Array.isArray(b)) {
        return a === b;
    }
    return defaultEquals(a, b);
}
/**
 * A hash consistent with {@link elementEquals}. Values that equal by value hash by
 * value: primitives; a box by its raw value; a `hashCode()` implementer through it; a
 * `Decimal` and a Temporal value (which declare `equals` but no `hashCode`) by their
 * normalized text; a `Duration` by its length; a `Date` by its time. Any other value
 * with `equals` hashes to one constant bucket, so `equals` decides. Everything else
 * hashes by identity.
 */
export function elementHashCode(value) {
    if (value === null || value === undefined) {
        return 0;
    }
    return typeof value === "object" ? objectHashCode(value) : primitiveHashCode(value);
}
function primitiveHashCode(value) {
    switch (typeof value) {
        case "number":
            return Number.isInteger(value) ? value | 0 : textHashCode(String(value));
        case "boolean":
            return value ? 1 : 0;
        case "function":
            return identityHash(value);
        case "symbol":
            return SYMBOL_BUCKET;
        default:
            return textHashCode(String(value));
    }
}
function objectHashCode(value) {
    if (Array.isArray(value)) {
        return identityHash(value);
    }
    const candidate = value;
    if (candidate.$boxed === true) {
        return elementHashCode(candidate.value);
    }
    if (typeof candidate.hashCode === "function") {
        return candidate.hashCode();
    }
    return taggedHashCode(value, Object.prototype.toString.call(value));
}
/** Decimal, Temporal and `Date` values by what their equality compares; others by `equals` or identity. */
function taggedHashCode(value, tag) {
    if (tag === "[object Decimal]" || isTemporalValue(tag)) {
        return textHashCode(String(value));
    }
    if (tag === "[object Temporal.Duration]") {
        return durationHashCode(value);
    }
    if (value instanceof Date) {
        return primitiveHashCode(value.getTime());
    }
    return hasEquals(value) ? EQUALS_ONLY_BUCKET : identityHash(value);
}
/** A duration's length (`PT5M` and `PT300S` are equal); one with calendar units by its text. */
function durationHashCode(duration) {
    const calendar = duration.years !== 0 || duration.months !== 0 || duration.weeks !== 0;
    return calendar
        ? textHashCode(String(duration))
        : primitiveHashCode(duration.total("nanoseconds"));
}
function isTemporalValue(tag) {
    return tag.startsWith("[object Temporal.") && tag !== "[object Temporal.Duration]";
}
/** A 32-bit string hash (`h * 31 + code unit`). */
function textHashCode(text) {
    let hash = 0;
    for (let index = 0; index < text.length; index++) {
        hash = (Math.imul(hash, 31) + text.charCodeAt(index)) | 0;
    }
    return hash;
}
/** The bucket of a value that declares `equals` but no `hashCode`. */
const EQUALS_ONLY_BUCKET = 0x2f6b1d3;
/** Symbols compare by identity but cannot always be weak keys: one bucket, `===` decides. */
const SYMBOL_BUCKET = 0x51b0;
function hasEquals(value) {
    return typeof value.equals === "function";
}
/**
 * Whether {@link elementEquals} can equal `value` to an object other than itself: the
 * keys a hash core must index by hash rather than key directly in a native `Map`.
 */
export function equalsByValue(value) {
    if (typeof value !== "object" || value === null || Array.isArray(value)) {
        return false;
    }
    const candidate = value;
    const tag = Object.prototype.toString.call(value);
    return (hasEquals(value) ||
        candidate.$boxed === true ||
        typeof candidate.hashCode === "function" ||
        tag === "[object Temporal.Duration]" ||
        value instanceof Date);
}
let identities;
let nextIdentity = 0;
/** A sequential number per object or function, created on first use. */
function identityHash(value) {
    identities ??= new WeakMap();
    const known = identities.get(value);
    if (known !== undefined) {
        return known;
    }
    nextIdentity = (nextIdentity + 1) | 0;
    identities.set(value, nextIdentity);
    return nextIdentity;
}
/**
 * `Comparer<T>.Default.Compare`: `null` / `undefined` first; numbers as
 * `double.CompareTo` (`NaN` first, `-0` equals `0`); `bigint`, `boolean` and strings by
 * value (strings ordinally, D30); a box by its raw value; `compareTo` implementers,
 * `Decimal` (`cmp`) and Temporal values (their constructor's `compare`) through their
 * own order. Anything else throws `ArgumentException`.
 */
export function defaultCompare(a, b) {
    if (a === b) {
        return 0;
    }
    if (a === null || a === undefined) {
        return b === null || b === undefined ? 0 : -1;
    }
    if (b === null || b === undefined) {
        return 1;
    }
    return compareValues(unboxed(a), unboxed(b));
}
function compareValues(a, b) {
    const kind = typeof a;
    if (kind === "number" && typeof b === "number") {
        return compareNumbers(a, b);
    }
    if (kind !== "object") {
        return comparePrimitives(a, b);
    }
    return compareObjects(a, b);
}
function compareNumbers(a, b) {
    if (Number.isNaN(a)) {
        return Number.isNaN(b) ? 0 : -1;
    }
    if (Number.isNaN(b)) {
        return 1;
    }
    return a < b ? -1 : a > b ? 1 : 0;
}
function comparePrimitives(a, b) {
    if (typeof a !== typeof b || !isComparablePrimitive(a)) {
        throwNotComparable();
    }
    return a < b ? -1 : a > b ? 1 : 0;
}
function isComparablePrimitive(value) {
    const kind = typeof value;
    return kind === "string" || kind === "bigint" || kind === "boolean";
}
function compareObjects(a, b) {
    const self = a;
    if (typeof self.compareTo === "function") {
        return self.compareTo(b);
    }
    if (Object.prototype.toString.call(a) === "[object Decimal]" && typeof self.cmp === "function") {
        return self.cmp(b);
    }
    const compare = self.constructor?.compare;
    if (typeof compare === "function" && isTemporal(a)) {
        return compare(a, b);
    }
    return throwNotComparable();
}
function isTemporal(value) {
    return Object.prototype.toString.call(value).startsWith("[object Temporal.");
}
function unboxed(value) {
    const box = value;
    return typeof value === "object" && box.$boxed === true ? box.value : value;
}
/** `Comparer<T>.Create(comparison)`. */
export function createComparer(comparison) {
    return { compare: comparison };
}
/** `EqualityComparer<T>.Default` as a value (a comparer argument). */
export const defaultEqualityComparer = {
    equals: elementEquals,
    getHashCode: elementHashCode,
};
/** `Comparer<T>.Default` as a value. */
export const defaultComparer = { compare: defaultCompare };
/**
 * `Comparer<T>.Default` typed for `T`: one comparer serves every `T` because
 * `defaultCompare` accepts any value (the one place that widens it).
 */
export function defaultComparerFor() {
    return defaultComparer;
}
/**
 * `EqualityComparer<T>.Default` typed for `T`: one comparer serves every `T`
 * because `elementEquals` / `elementHashCode` accept any value.
 */
export function defaultEqualityComparerFor() {
    return defaultEqualityComparer;
}
/** The comparison function a {@link ComparisonArgument} stands for. */
export function comparisonOf(argument) {
    if (argument === null || argument === undefined) {
        return defaultCompare;
    }
    if (typeof argument === "function") {
        return argument;
    }
    return (a, b) => argument.compare(a, b);
}
