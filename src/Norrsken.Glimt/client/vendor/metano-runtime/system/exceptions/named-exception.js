import { Exception } from "./exception.js";
/**
 * The `Exception` standing for a .NET exception type the runtime does not define
 * (`System.IO.IOException`, …): the message stays the one C# passed, and `name` /
 * `toString()` report the C# type, as .NET's `GetType().Name` and `ToString()` do.
 * Type tests cannot tell it apart from other exceptions; the compiler reports each
 * construction (MS0001). Module-internal: generated code builds it through
 * {@link namedException}.
 */
class NamedException extends Exception {
    name;
    #typeNamespace;
    constructor(typeNamespace, typeName, message, innerException) {
        super(message, innerException);
        this.name = typeName;
        this.#typeNamespace = typeNamespace;
    }
    get $typeNamespace() {
        return this.#typeNamespace;
    }
}
/**
 * `new <typeNamespace>.<typeName>(message, innerException)` for a .NET exception
 * type the runtime does not define: an {@link Exception} that keeps the message
 * and reports the C# type as its identity.
 */
export function namedException(typeNamespace, typeName, message, innerException) {
    return new NamedException(typeNamespace, typeName, message, innerException);
}
