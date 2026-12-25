import { SystemException } from "./system-exception.js";
/** The message `new System.NotSupportedException()` carries on .NET. */
const NOT_SUPPORTED_EXCEPTION_MESSAGE = "Specified method is not supported.";
let NotSupportedException$rt;
/** Mirrors `System.NotSupportedException`: an operation the runtime does not implement. */
export class NotSupportedException extends SystemException {
    name = "NotSupportedException";
    constructor(message, innerException) {
        super(message ?? NOT_SUPPORTED_EXCEPTION_MESSAGE, innerException);
    }
    /**
     * The runtime type descriptor of `System.NotSupportedException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (NotSupportedException$rt ??= {
            kind: "class",
            name: "NotSupportedException",
            fullName: "System.NotSupportedException",
            namespace: "System",
            ctor: NotSupportedException,
            base: () => SystemException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new NotSupportedException(),
            test: (value) => value instanceof NotSupportedException,
        });
    }
}
