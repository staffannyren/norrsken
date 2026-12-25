import { isBigInt, isBool, isByte, isChar, isDecimal, isFloat32, isFloat64, isGuid, isInt16, isInt32, isInt64, isSByte, isString, isUInt16, isUInt32, isUInt64, } from "../../type-checking/index.js";
// Plain data literals: they reference the validating checks, never call them at load time.
// C# `long`, `ulong` and `BigInteger` are JS `bigint` (spec 012), so their checks take a bigint.
export const BooleanType = {
    kind: "primitive",
    name: "Boolean",
    fullName: "System.Boolean",
    namespace: "System",
    primitive: "Boolean",
    test: isBool,
    default: () => false,
    create: () => false,
};
export const ByteType = {
    kind: "primitive",
    name: "Byte",
    fullName: "System.Byte",
    namespace: "System",
    primitive: "Byte",
    test: isByte,
    default: () => 0,
    create: () => 0,
};
export const SByteType = {
    kind: "primitive",
    name: "SByte",
    fullName: "System.SByte",
    namespace: "System",
    primitive: "SByte",
    test: isSByte,
    default: () => 0,
    create: () => 0,
};
export const Int16Type = {
    kind: "primitive",
    name: "Int16",
    fullName: "System.Int16",
    namespace: "System",
    primitive: "Int16",
    test: isInt16,
    default: () => 0,
    create: () => 0,
};
export const UInt16Type = {
    kind: "primitive",
    name: "UInt16",
    fullName: "System.UInt16",
    namespace: "System",
    primitive: "UInt16",
    test: isUInt16,
    default: () => 0,
    create: () => 0,
};
export const Int32Type = {
    kind: "primitive",
    name: "Int32",
    fullName: "System.Int32",
    namespace: "System",
    primitive: "Int32",
    test: isInt32,
    default: () => 0,
    create: () => 0,
};
export const UInt32Type = {
    kind: "primitive",
    name: "UInt32",
    fullName: "System.UInt32",
    namespace: "System",
    primitive: "UInt32",
    test: isUInt32,
    default: () => 0,
    create: () => 0,
};
export const Int64Type = {
    kind: "primitive",
    name: "Int64",
    fullName: "System.Int64",
    namespace: "System",
    primitive: "Int64",
    test: isInt64,
    default: () => 0n,
    create: () => 0n,
};
export const UInt64Type = {
    kind: "primitive",
    name: "UInt64",
    fullName: "System.UInt64",
    namespace: "System",
    primitive: "UInt64",
    test: isUInt64,
    default: () => 0n,
    create: () => 0n,
};
export const SingleType = {
    kind: "primitive",
    name: "Single",
    fullName: "System.Single",
    namespace: "System",
    primitive: "Single",
    test: isFloat32,
    default: () => 0,
    create: () => 0,
};
export const DoubleType = {
    kind: "primitive",
    name: "Double",
    fullName: "System.Double",
    namespace: "System",
    primitive: "Double",
    test: isFloat64,
    default: () => 0,
    create: () => 0,
};
export const BigIntegerType = {
    kind: "primitive",
    name: "BigInteger",
    fullName: "System.BigInteger",
    namespace: "System",
    primitive: "BigInteger",
    test: isBigInt,
    default: () => 0n,
    create: () => 0n,
};
export const CharType = {
    kind: "primitive",
    name: "Char",
    fullName: "System.Char",
    namespace: "System",
    primitive: "Char",
    test: isChar,
    default: () => "\0",
    create: () => "\0",
};
export const StringType = {
    kind: "primitive",
    name: "String",
    fullName: "System.String",
    namespace: "System",
    primitive: "String",
    test: isString,
};
export const GuidType = {
    kind: "primitive",
    name: "Guid",
    fullName: "System.Guid",
    namespace: "System",
    primitive: "Guid",
    test: isGuid,
    default: () => "00000000-0000-0000-0000-000000000000",
    create: () => "00000000-0000-0000-0000-000000000000",
};
/** `decimal`: recognized by the decimal.js `Symbol.toStringTag`; its `default`/`create` factories live in `decimal-type-defaults.ts`. */
export const DecimalType = {
    kind: "primitive",
    name: "Decimal",
    fullName: "System.Decimal",
    namespace: "System",
    primitive: "Decimal",
    test: isDecimal,
};
