import { ArgumentException } from "../exceptions/argument-exception.js";
import { ownRuntimeType } from "./constructor-descriptor.js";
/**
 * The hand-written counterpart of C# `typeof(Foo)`: a class whose own `$runtimeType` is a
 * descriptor, or a descriptor itself. Anything else is an `ArgumentException`.
 */
export function getRuntimeTypeFromType(constructorOrDescriptor) {
    const own = ownRuntimeType(constructorOrDescriptor);
    if (own !== undefined) {
        return own;
    }
    if (isRuntimeType(constructorOrDescriptor)) {
        return constructorOrDescriptor;
    }
    throw new ArgumentException("The value is neither a class with a runtime type descriptor nor a runtime type descriptor.", "constructorOrDescriptor");
}
function isRuntimeType(value) {
    return (value !== null &&
        typeof value === "object" &&
        typeof value.kind === "string" &&
        typeof value.test === "function");
}
