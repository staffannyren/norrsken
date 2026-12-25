import { SystemException } from "./system-exception.js";
/** The message `new System.TimeoutException()` carries on .NET. */
const TIMEOUT_EXCEPTION_MESSAGE = "The operation has timed out.";
let TimeoutException$rt;
/** Mirrors `System.TimeoutException`: an operation that did not finish in its allotted time. */
export class TimeoutException extends SystemException {
    name = "TimeoutException";
    constructor(message, innerException) {
        super(message ?? TIMEOUT_EXCEPTION_MESSAGE, innerException);
    }
    /**
     * The runtime type descriptor of `System.TimeoutException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (TimeoutException$rt ??= {
            kind: "class",
            name: "TimeoutException",
            fullName: "System.TimeoutException",
            namespace: "System",
            ctor: TimeoutException,
            base: () => SystemException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new TimeoutException(),
            test: (value) => value instanceof TimeoutException,
        });
    }
}
