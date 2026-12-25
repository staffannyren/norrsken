/** The underlying type of a numeric enum whose descriptor names none, the C# default. */
export const DEFAULT_ENUM_INTEGER_TYPE = "System.Int32";
/** Whether a numeric enum's values are `bigint`s: its underlying type is 64-bit (#701). */
export function holdsBigInts(descriptor) {
    return descriptor.numberType === "System.Int64" || descriptor.numberType === "System.UInt64";
}
/**
 * The declared members of a numeric enum, as `[name, value]` pairs: the
 * entries of its `as const` object whose value is a number of the enum's
 * representation (a `bigint` for a 64-bit enum, a `number` otherwise). A
 * hand-written TS `enum` object's reverse mapping (string values) is skipped.
 */
export function numericEnumMembers(descriptor) {
    const representation = holdsBigInts(descriptor) ? "bigint" : "number";
    return Object.entries(descriptor.values).filter((member) => typeof member[1] === representation);
}
