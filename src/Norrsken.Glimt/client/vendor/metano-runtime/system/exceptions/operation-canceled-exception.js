import { SystemException } from "./system-exception.js";
/** The message `new System.OperationCanceledException()` carries on .NET. */
const OPERATION_CANCELED_EXCEPTION_MESSAGE = "The operation was canceled.";
let OperationCanceledException$rt;
/** Mirrors `System.OperationCanceledException`: an operation stopped by its cancellation. */
export class OperationCanceledException extends SystemException {
    name = "OperationCanceledException";
    constructor(message, innerException) {
        super(message ?? OPERATION_CANCELED_EXCEPTION_MESSAGE, innerException);
    }
    /**
     * The runtime type descriptor of `System.OperationCanceledException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (OperationCanceledException$rt ??= {
            kind: "class",
            name: "OperationCanceledException",
            fullName: "System.OperationCanceledException",
            namespace: "System",
            ctor: OperationCanceledException,
            base: () => SystemException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new OperationCanceledException(),
            test: (value) => value instanceof OperationCanceledException,
        });
    }
}
