import { Exception } from "./exception.js";
/** The message `new System.SystemException()` carries on .NET. */
const SYSTEM_EXCEPTION_MESSAGE = "System error.";
let SystemException$rt;
/** Mirrors `System.SystemException`, the base of the exceptions the runtime raises itself. */
export class SystemException extends Exception {
    name = "SystemException";
    constructor(message, innerException) {
        super(message ?? SYSTEM_EXCEPTION_MESSAGE, innerException);
    }
    /**
     * The runtime type descriptor of `System.SystemException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (SystemException$rt ??= {
            kind: "class",
            name: "SystemException",
            fullName: "System.SystemException",
            namespace: "System",
            ctor: SystemException,
            base: () => Exception.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new SystemException(),
            test: (value) => value instanceof SystemException,
        });
    }
}
