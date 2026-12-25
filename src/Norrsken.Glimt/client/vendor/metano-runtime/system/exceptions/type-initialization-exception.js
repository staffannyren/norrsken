import { SystemException } from "./system-exception.js";
let TypeInitializationException$rt;
/**
 * Mirrors `System.TypeInitializationException`: a type's static constructor (or one
 * of its static field initializers) threw. The original exception is the inner
 * exception (`cause`). `typeName` is the name .NET reports: the namespace-qualified
 * metadata name of a top-level type (`MyApp.Pair\`1`, no type arguments), and only the
 * metadata name of a nested type (`Inner`).
 */
export class TypeInitializationException extends SystemException {
    name = "TypeInitializationException";
    typeName;
    constructor(typeName, innerException) {
        super(`The type initializer for '${typeName}' threw an exception.`, innerException);
        this.typeName = typeName;
    }
    /**
     * The runtime type descriptor of `System.TypeInitializationException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (TypeInitializationException$rt ??= {
            kind: "class",
            name: "TypeInitializationException",
            fullName: "System.TypeInitializationException",
            namespace: "System",
            ctor: TypeInitializationException,
            base: () => SystemException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            test: (value) => value instanceof TypeInitializationException,
        });
    }
}
