/** The wildcard descriptor: every value passes. */
export const UnknownType = {
    kind: "unknown",
    name: "Unknown",
    fullName: "Unknown",
    namespace: "",
    test: (_value) => true,
};
/** `System.Object`: any value but `null` and `undefined`. */
export const ObjectType = {
    kind: "object",
    name: "Object",
    fullName: "System.Object",
    namespace: "System",
    test: (value) => value != null,
};
/** `System.Array`: a native array, its element type erased. */
export const ArrayType = {
    kind: "array",
    name: "Array",
    fullName: "System.Array",
    namespace: "System",
    test: (value) => Array.isArray(value),
};
/** `System.Delegate`: any function. */
export const DelegateType = {
    kind: "delegate",
    name: "Delegate",
    fullName: "System.Delegate",
    namespace: "System",
    test: (value) => typeof value === "function",
};
