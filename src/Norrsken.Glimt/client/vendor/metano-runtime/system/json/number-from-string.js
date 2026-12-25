import { lazyValue } from "../lazy-value.js";
/**
 * System.Text.Json's grammar for numbers read from JSON strings
 * (`JsonNumberHandling.AllowReadingFromString`, FR-048), measured on .NET 10:
 *
 * - signed integers (`SByte`, `Int16`, `Int32`, `Int64`): an optional `+` or
 *   `-`, then ASCII digits, leading zeros allowed, within the type's range;
 * - unsigned integers (`Byte`, `UInt16`, `UInt32`, `UInt64`): ASCII digits
 *   only, so `"+5"` and `"-0"` are rejected;
 * - the 64-bit integers (`Int64`, `UInt64`) read exactly (spec 012 FR-054):
 *   `readExactNumberText` answers a `bigint` within the type's range, where
 *   the other integers answer a `number`;
 * - `Single` / `Double`: the exact texts `NaN`, `Infinity` and `-Infinity`,
 *   or an optional sign, digits with an optional `.` (`"1."`, `".5"` and
 *   `"01.5"` included) and an optional exponent; a value that overflows the
 *   type is rejected, one that underflows reads as zero;
 * - `Decimal`: the same text without the named literals, within
 *   ±79228162514264337593543950335 after rounding (`decimal-text.ts`).
 *
 * No whitespace, hex, digit separator, empty string or other spelling is
 * accepted.
 */
/** Signed integer text: an optional sign, then ASCII digits. */
const SIGNED_INTEGER_PATTERN = /^[+-]?[0-9]+$/;
/** Unsigned integer text: ASCII digits only, without any sign. */
const UNSIGNED_INTEGER_PATTERN = /^[0-9]+$/;
/**
 * The JSON integer tokens a number leaf may hold — the text of a
 * `JSON.rawJSON` leaf `serialize` wrote or of the `JsonNumberText` a
 * `deserializeText` read (#457): `-?(0|[1-9][0-9]*)`, unsigned without the
 * sign. Unlike the string grammars above, a token takes no leading zero, no
 * `+` and no fraction or exponent, so `-0` reads `0` and `1.0`, `1e3` and
 * `05` are not tokens (spec 012 FR-052, R7).
 */
const SIGNED_INTEGER_TOKEN_PATTERN = /^-?(0|[1-9][0-9]*)$/;
const UNSIGNED_INTEGER_TOKEN_PATTERN = /^(0|[1-9][0-9]*)$/;
/** Floating-point and decimal text: sign, integer digits, fraction digits, exponent. */
export const REAL_NUMBER_PATTERN = /^[+-]?(?:(?<integer>[0-9]+)(?:\.(?<fraction>[0-9]*))?|\.(?<bareFraction>[0-9]+))(?:[eE](?<exponent>[+-]?[0-9]+))?$/;
const LEADING_ZEROS_PATTERN = /^0+/;
/** The named floating-point literals, matched case-sensitively. */
const FLOATING_POINT_LITERALS = /* @__PURE__ */ new Map([
    ["NaN", NaN],
    ["Infinity", Infinity],
    ["-Infinity", -Infinity],
]);
/**
 * `2^128 − 2^103`, half-way between `Single.MaxValue` and `2^128`: a `Single`
 * text at or past it rounds to infinity (measured: `"3.4028235677973366e38"`
 * reads, the exact midpoint throws). It is a double, so a parsed double
 * equal to it is the only case the text itself must decide.
 */
const SINGLE_OVERFLOW = {
    limit: 340282356779733661637539395458142568448n,
    scale: 0,
};
/** {@link SINGLE_OVERFLOW} as a double: 2^128 − 2^103 is one. */
const SINGLE_OVERFLOW_AS_DOUBLE = 3.4028235677973366e38;
/**
 * Reads the integer grammar within `[min, max]`; `ofValue` converts the
 * exact `bigint` into the value the reader answers (the `bigint` itself for
 * the 64-bit types, a `number` elsewhere).
 */
function integerReader(pattern, min, max, ofValue) {
    return (text) => {
        if (!pattern.test(text)) {
            return undefined;
        }
        const value = BigInt(text);
        // The bigint has no negative zero, so `"-0"` reads as `0`.
        return isWithinRange(value, min, max) ? ofValue(value) : undefined;
    };
}
function isWithinRange(value, min, max) {
    return value >= min && value <= max;
}
/**
 * Reads the floating-point grammar; `staysFinite` rejects a value that
 * overflows the target type, and `round` brings the double to the target's
 * precision (a `Single` rounds to single precision, #695).
 */
function floatingPointReader(staysFinite, round) {
    return (text) => {
        const literal = FLOATING_POINT_LITERALS.get(text);
        if (literal !== undefined) {
            return literal;
        }
        const parts = REAL_NUMBER_PATTERN.exec(text);
        if (parts === null) {
            return undefined;
        }
        const value = Number(text);
        return staysFinite(parts, value) ? round(value) : undefined;
    };
}
function fitsDouble(_, value) {
    return Number.isFinite(value);
}
/** The largest `Single`, `(2 − 2^-23) × 2^127`. */
const SINGLE_MAX_VALUE = 3.4028234663852886e38;
/**
 * A finite double that {@link fitsSingle} accepted, rounded to single
 * precision (#695). Only the threshold double itself would round to an
 * infinity (a tie to even); its text was below the threshold, so it is
 * `±Single.MaxValue`.
 */
function roundToFiniteSingle(value) {
    const single = Math.fround(value);
    return Number.isFinite(single) || !Number.isFinite(value)
        ? single
        : Math.sign(single) * SINGLE_MAX_VALUE;
}
/**
 * Whether the text stays below the `Single` overflow threshold. The double
 * is already rounded, so it decides every case but one: a double equal to
 * the threshold, where the exact text decides.
 */
function fitsSingle(parts, value) {
    const magnitude = Math.abs(value);
    if (magnitude !== SINGLE_OVERFLOW_AS_DOUBLE) {
        return magnitude < SINGLE_OVERFLOW_AS_DOUBLE;
    }
    return isBelow(significandPartsOf(parts), SINGLE_OVERFLOW);
}
/** The range of each integer type. */
const INTEGER_RANGES = /* @__PURE__ */ lazyValue(() => ({
    "System.Byte": [0n, 255n],
    "System.SByte": [-128n, 127n],
    "System.Int16": [-32768n, 32767n],
    "System.UInt16": [0n, 65535n],
    "System.Int32": [-2147483648n, 2147483647n],
    "System.UInt32": [0n, 4294967295n],
    "System.Int64": [-9223372036854775808n, 9223372036854775807n],
    "System.UInt64": [0n, 18446744073709551615n],
}));
/** Whether `value` fits `numberType`'s integer range. */
export function isWithinIntegerRange(value, numberType) {
    const [min, max] = INTEGER_RANGES()[numberType];
    return isWithinRange(value, min, max);
}
/** The unsigned integer types, read from digits only. */
const UNSIGNED_INTEGER_TYPES = /* @__PURE__ */ new Set([
    "System.Byte",
    "System.UInt16",
    "System.UInt32",
    "System.UInt64",
]);
/** Whether `numberType` is an unsigned integer type, which takes no sign. */
export function isUnsignedIntegerType(numberType) {
    return UNSIGNED_INTEGER_TYPES.has(numberType);
}
/** The integers that read exactly, as the `bigint` they compute (spec 012 FR-054). */
const EXACT_INTEGER_TYPES = /* @__PURE__ */ new Set([
    "System.Int64",
    "System.UInt64",
]);
/** The value of a strict read: the `bigint` for a 64-bit type, its `number` elsewhere. */
function integerValueOf(numberType) {
    return EXACT_INTEGER_TYPES.has(numberType) ? (value) => value : (value) => Number(value);
}
/**
 * A reader of the integers in `numberType`'s range, spelled as `pattern`
 * allows.
 */
function integerTextReader(numberType, pattern, ofValue) {
    const [min, max] = INTEGER_RANGES()[numberType];
    return integerReader(pattern, min, max, ofValue);
}
/** Every integer type read by `patternOf` its type and `ofValue` its value. */
function integerReadersOf(patternOf, ofValue) {
    const numberTypes = Object.keys(INTEGER_RANGES());
    return Object.fromEntries(numberTypes.map((numberType) => [
        numberType,
        integerTextReader(numberType, patternOf(numberType), ofValue(numberType)),
    ]));
}
/** Signed integer types take an optional sign; unsigned ones digits only. */
const STRICT_INTEGER_READERS = /* @__PURE__ */ lazyValue(() => integerReadersOf((numberType) => UNSIGNED_INTEGER_TYPES.has(numberType) ? UNSIGNED_INTEGER_PATTERN : SIGNED_INTEGER_PATTERN, integerValueOf));
/**
 * Every integer type with an optional sign, as `Enum.TryParse` reads one
 * (`readEnumIntegerText`): a `number`, or the exact `bigint` of a 64-bit
 * underlying type, whose enum values are `bigint`s (#701).
 */
const ENUM_INTEGER_READERS = /* @__PURE__ */ lazyValue(() => integerReadersOf(() => SIGNED_INTEGER_PATTERN, integerValueOf));
/** Every integer type's number-leaf tokens, answered as the exact `bigint` in range. */
const INTEGER_TOKEN_READERS = /* @__PURE__ */ lazyValue(() => integerReadersOf((numberType) => UNSIGNED_INTEGER_TYPES.has(numberType)
    ? UNSIGNED_INTEGER_TOKEN_PATTERN
    : SIGNED_INTEGER_TOKEN_PATTERN, () => (value) => value));
const NUMBER_TEXT_READERS = /* @__PURE__ */ lazyValue(() => ({
    ...STRICT_INTEGER_READERS(),
    "System.Single": floatingPointReader(fitsSingle, roundToFiniteSingle),
    "System.Double": floatingPointReader(fitsDouble, (value) => value),
}));
/**
 * The number `text` spells as a `numberType`, or `undefined` when System.Text.Json
 * rejects it. The 64-bit types answer a `bigint` in range (spec 012 FR-054);
 * the rest answer a `number`.
 */
export function readExactNumberText(text, numberType) {
    return NUMBER_TEXT_READERS()[numberType](text);
}
/**
 * The number `text` spells as a `numberType`, as the `number` a `primitive`
 * descriptor's slot holds: the 64-bit answer of `readExactNumberText` is
 * read as a `number` there (spec 012 FR-054), which is exact only up to
 * 2^53 — the exact digits of a `long` / `ulong` need the `int64` descriptor.
 */
export function readNumberTextAsNumber(text, numberType) {
    const value = readExactNumberText(text, numberType);
    return typeof value === "bigint" ? Number(value) : value;
}
/**
 * The `bigint` the JSON integer token `text` spells as a `numberType`, or
 * `undefined` when the text is not a token of the type or is out of range
 * (spec 012 FR-052).
 */
export function readIntegerToken(text, numberType) {
    return INTEGER_TOKEN_READERS()[numberType](text);
}
/**
 * The integer an enum key `text` spells within the range of its underlying
 * `numberType`, with an optional sign whatever the type, as `Enum.TryParse`
 * reads it (`"+5"` and `"-0"` read for a `byte` enum); `undefined` otherwise.
 */
export function readEnumIntegerText(text, numberType) {
    return ENUM_INTEGER_READERS()[numberType](text);
}
/** The digits of a matched number text as `significand × 10^exponent`, without its sign. */
export function significandPartsOf(parts) {
    const { integer = "", fraction = "", bareFraction = "", exponent = "0" } = parts.groups ?? {};
    const fractionDigits = fraction + bareFraction;
    const integerIsZero = leadingZerosOf(integer) === integer.length;
    return {
        significand: (integer + fractionDigits).replace(LEADING_ZEROS_PATTERN, ""),
        exponent: Number(exponent) - fractionDigits.length,
        leadingFractionZeros: integerIsZero ? leadingZerosOf(fractionDigits) : 0,
    };
}
function leadingZerosOf(digits) {
    return LEADING_ZEROS_PATTERN.exec(digits)?.[0].length ?? 0;
}
/** Whether `value` is strictly below `bound`. */
function isBelow(value, bound) {
    return compareMagnitude(value, bound) < 0;
}
/**
 * The sign of `value − bound`, computed exactly: the digit counts decide
 * first, so a huge exponent never builds a huge power of ten.
 */
function compareMagnitude(value, bound) {
    if (value.significand === "") {
        return -1;
    }
    const shift = value.exponent + bound.scale;
    const digitDifference = value.significand.length + shift - bound.limit.toString().length;
    if (digitDifference !== 0) {
        return Math.sign(digitDifference);
    }
    return compareShifted(BigInt(value.significand), shift, bound.limit);
}
/** The sign of `significand × 10^shift − limit`. */
function compareShifted(significand, shift, limit) {
    const [left, right] = shift >= 0
        ? [significand * 10n ** BigInt(shift), limit]
        : [significand, limit * 10n ** BigInt(-shift)];
    return left === right ? 0 : left < right ? -1 : 1;
}
