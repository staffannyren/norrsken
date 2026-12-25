import { SystemException } from "./system-exception.js";
/** The message `new System.NullReferenceException()` carries on .NET. */
const NULL_REFERENCE_EXCEPTION_MESSAGE = "Object reference not set to an instance of an object.";
let NullReferenceException$rt;
/** Mirrors `System.NullReferenceException`: a member access on `null`. */
export class NullReferenceException extends SystemException {
    name = "NullReferenceException";
    constructor(message, innerException) {
        super(message ?? NULL_REFERENCE_EXCEPTION_MESSAGE, innerException);
    }
    /**
     * The runtime type descriptor of `System.NullReferenceException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (NullReferenceException$rt ??= {
            kind: "class",
            name: "NullReferenceException",
            fullName: "System.NullReferenceException",
            namespace: "System",
            ctor: NullReferenceException,
            base: () => SystemException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new NullReferenceException(),
            test: (value) => value instanceof NullReferenceException,
        });
    }
}
