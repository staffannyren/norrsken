import { INT64_MAX, INT64_MIN, UINT64_MAX } from "../system/int64.js";
// ─── String types ───────────────────────────────────────
/** C# `char` → single-character string */
export function isChar(value) {
    return typeof value === "string" && value.length === 1;
}
/** C# `string` */
export function isString(value) {
    return typeof value === "string";
}
// ─── Integer types ──────────────────────────────────────
/** C# `byte` (0..255) */
export function isByte(value) {
    return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 255;
}
/** C# `sbyte` (-128..127) */
export function isSByte(value) {
    return typeof value === "number" && Number.isInteger(value) && value >= -128 && value <= 127;
}
/** C# `short` / `Int16` (-32768..32767) */
export function isInt16(value) {
    return typeof value === "number" && Number.isInteger(value) && value >= -32768 && value <= 32767;
}
/** C# `ushort` / `UInt16` (0..65535) */
export function isUInt16(value) {
    return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 65535;
}
/** C# `int` / `Int32` (-2147483648..2147483647) */
export function isInt32(value) {
    return (typeof value === "number" &&
        Number.isInteger(value) &&
        value >= -2147483648 &&
        value <= 2147483647);
}
/** C# `uint` / `UInt32` (0..4294967295) */
export function isUInt32(value) {
    return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 4294967295;
}
// ─── 64-bit integer checks (bigint) ──────────────────────
/**
 * C# `long` / `Int64`, a `bigint`: the whole `long` range, so values beyond
 * 2^53 keep every digit (spec 012 FR-048).
 */
export function isInt64(value) {
    return typeof value === "bigint" && value >= INT64_MIN && value <= INT64_MAX;
}
/** C# `ulong` / `UInt64`, a `bigint`: the whole `ulong` range (spec 012 FR-048). */
export function isUInt64(value) {
    return typeof value === "bigint" && value >= 0n && value <= UINT64_MAX;
}
// ─── Floating-point types ───────────────────────────────
/** C# `float` / `Single` */
export function isFloat32(value) {
    return typeof value === "number";
}
/** C# `double` / `Double` */
export function isFloat64(value) {
    return typeof value === "number";
}
// ─── Other primitive types ──────────────────────────────
/** C# `bool` */
export function isBool(value) {
    return typeof value === "boolean";
}
/** C# `BigInteger` */
export function isBigInt(value) {
    return typeof value === "bigint";
}
// ─── Guid ───────────────────────────────────────────────
/** C# `Guid`: a `UUID`, which is a string at run time (the brand is a compile-time fact). */
export function isGuid(value) {
    return typeof value === "string";
}
// ─── Decimal ────────────────────────────────────────────
/**
 * C# `decimal`: a decimal.js value, recognized by its `Symbol.toStringTag` so decimal.js is
 * never imported (an `instanceof` would also miss a value of another decimal.js clone).
 */
export function isDecimal(value) {
    return Object.prototype.toString.call(value) === "[object Decimal]";
}
