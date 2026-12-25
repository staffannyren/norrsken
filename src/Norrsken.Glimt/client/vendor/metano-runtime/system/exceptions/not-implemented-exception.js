import { SystemException } from "./system-exception.js";
/** The message `new System.NotImplementedException()` carries on .NET. */
const NOT_IMPLEMENTED_EXCEPTION_MESSAGE = "The method or operation is not implemented.";
let NotImplementedException$rt;
/** Mirrors `System.NotImplementedException`: a member that has no implementation yet. */
export class NotImplementedException extends SystemException {
    name = "NotImplementedException";
    constructor(message, innerException) {
        super(message ?? NOT_IMPLEMENTED_EXCEPTION_MESSAGE, innerException);
    }
    /**
     * The runtime type descriptor of `System.NotImplementedException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (NotImplementedException$rt ??= {
            kind: "class",
            name: "NotImplementedException",
            fullName: "System.NotImplementedException",
            namespace: "System",
            ctor: NotImplementedException,
            base: () => SystemException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new NotImplementedException(),
            test: (value) => value instanceof NotImplementedException,
        });
    }
}
