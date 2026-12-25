/**
 * `Enum.IsDefined`: whether `value` is one of the declared members. A string is checked
 * against the member names, as .NET does (a `[StringEnum]` also accepts its values); anything
 * else against the declared values, so a combined `[Flags]` value is not defined.
 */
export function enumIsDefined(type, value) {
    if (typeof value === "string") {
        return type.names.includes(value) || (type.kind === "stringEnum" && isDeclared(type, value));
    }
    return isDeclared(type, value);
}
function isDeclared(type, value) {
    return type.values.includes(value);
}
