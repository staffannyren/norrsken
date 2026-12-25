import { ArgumentException } from "../exceptions/argument-exception.js";
import { OverflowException } from "../exceptions/overflow-exception.js";
const INTEGER_TEXT = /^[+-]?\d+$/;
const INT32 = { bits: 32, signed: true, overflowTarget: "an Int32" };
const UNDERLYING = {
    Byte: { bits: 8, signed: false, overflowTarget: "an unsigned byte" },
    SByte: { bits: 8, signed: true, overflowTarget: "a signed byte" },
    Int16: { bits: 16, signed: true, overflowTarget: "an Int16" },
    UInt16: { bits: 16, signed: false, overflowTarget: "a UInt16" },
    Int32: INT32,
    UInt32: { bits: 32, signed: false, overflowTarget: "a UInt32" },
    Int64: { bits: 64, signed: true, overflowTarget: "an Int64" },
    UInt64: { bits: 64, signed: false, overflowTarget: "a UInt64" },
};
/**
 * `Enum.ToObject` / `Enum.Parse`, faithful to .NET (spec 011 FR-024).
 *
 * - An integral `number` or a `bigint` (`ToObject`) wraps to the underlying type's width, an
 *   undeclared value included, and never throws.
 * - A string (`Parse`) is either, as a whole, an integer in the underlying type's range
 *   (`OverflowException` outside it), or a comma-separated list of member names, OR-ed in the
 *   underlying type's width (case-sensitive unless `ignoreCase`). An unknown name throws
 *   `ArgumentException` naming the whole input.
 * - A `[StringEnum]` maps a number through its members' C# values (`ordinals`, by default their
 *   positions) and a name to its value.
 */
export function enumFromRaw(type, raw, ignoreCase = false) {
    if (typeof raw === "string") {
        return fromText(type, raw, ignoreCase);
    }
    if (typeof raw === "bigint" || (typeof raw === "number" && Number.isInteger(raw))) {
        return fromInteger(type, wrap(type, BigInt(raw)));
    }
    throw new ArgumentException("The value passed in must be an enum base or an underlying type for an enum, such as an Int32.", "value");
}
function fromText(type, text, ignoreCase) {
    const trimmed = text.trim();
    if (trimmed === "") {
        throw new ArgumentException("Must specify valid information for parsing in the string.", "value");
    }
    if (INTEGER_TEXT.test(trimmed)) {
        return fromInteger(type, inRange(type, BigInt(trimmed)));
    }
    const combined = trimmed
        .split(",")
        .reduce((value, token) => value | memberRaw(type, token.trim(), ignoreCase, text), 0n);
    return fromInteger(type, wrap(type, combined));
}
/** The C# value of the member named `name`; an unknown name throws, naming the whole `input`. */
function memberRaw(type, name, ignoreCase, input) {
    const index = indexOfName(type, name, ignoreCase);
    if (index < 0) {
        throw new ArgumentException(`Requested value '${input}' was not found.`);
    }
    return type.kind === "stringEnum"
        ? BigInt(ordinalAt(type, index))
        : BigInt(type.values[index]);
}
/** The enum value of the C# integer `raw`: a `bigint` for a 64-bit underlying type (#701), else a `number`. */
function fromInteger(type, raw) {
    if (type.kind === "stringEnum") {
        const index = type.values.findIndex((_, at) => BigInt(ordinalAt(type, at)) === raw);
        return (index < 0 ? String(raw) : type.values[index]);
    }
    return (underlyingOf(type).bits === 64 ? raw : Number(raw));
}
function ordinalAt(type, index) {
    return type.ordinals?.[index] ?? index;
}
function underlyingOf(type) {
    return UNDERLYING[type.underlying ?? "Int32"] ?? INT32;
}
function wrap(type, raw) {
    const { bits, signed } = underlyingOf(type);
    return signed ? BigInt.asIntN(bits, raw) : BigInt.asUintN(bits, raw);
}
function inRange(type, raw) {
    if (wrap(type, raw) !== raw) {
        throw new OverflowException(`Value was either too large or too small for ${underlyingOf(type).overflowTarget}.`);
    }
    return raw;
}
function indexOfName(type, name, ignoreCase) {
    if (!ignoreCase) {
        return type.names.indexOf(name);
    }
    const lower = name.toLowerCase();
    return type.names.findIndex((candidate) => candidate.toLowerCase() === lower);
}
