import { InvalidOperationException } from "./invalid-operation-exception.js";
/** The message `new System.ObjectDisposedException(objectName)` carries on .NET. */
const OBJECT_DISPOSED_EXCEPTION_MESSAGE = "Cannot access a disposed object.";
let ObjectDisposedException$rt;
/**
 * Mirrors `System.ObjectDisposedException`: a call on an object that was
 * disposed. As on .NET, a non-empty object name is appended to the message on
 * a new line (`Object name: '<name>'.`). The object name comes first, as in
 * .NET's `ObjectDisposedException(objectName, message)`.
 */
export class ObjectDisposedException extends InvalidOperationException {
    name = "ObjectDisposedException";
    objectName;
    constructor(objectName, message, innerException) {
        super(withObjectName(message ?? OBJECT_DISPOSED_EXCEPTION_MESSAGE, objectName), innerException);
        this.objectName = objectName ?? "";
    }
    /**
     * The runtime type descriptor of `System.ObjectDisposedException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (ObjectDisposedException$rt ??= {
            kind: "class",
            name: "ObjectDisposedException",
            fullName: "System.ObjectDisposedException",
            namespace: "System",
            ctor: ObjectDisposedException,
            base: () => InvalidOperationException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            test: (value) => value instanceof ObjectDisposedException,
        });
    }
}
/** `message` followed by .NET's `\nObject name: '<name>'.` line when there is an object name. */
function withObjectName(message, objectName) {
    return objectName ? `${message}\nObject name: '${objectName}'.` : message;
}
