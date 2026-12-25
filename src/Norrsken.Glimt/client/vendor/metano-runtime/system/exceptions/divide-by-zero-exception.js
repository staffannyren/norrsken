import { ArithmeticException } from "./arithmetic-exception.js";
/** The message `new System.DivideByZeroException()` carries on .NET. */
const DIVIDE_BY_ZERO_EXCEPTION_MESSAGE = "Attempted to divide by zero.";
let DivideByZeroException$rt;
/** Mirrors `System.DivideByZeroException`: an integral or decimal division by zero. */
export class DivideByZeroException extends ArithmeticException {
    name = "DivideByZeroException";
    constructor(message, innerException) {
        super(message ?? DIVIDE_BY_ZERO_EXCEPTION_MESSAGE, innerException);
    }
    /**
     * The runtime type descriptor of `System.DivideByZeroException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (DivideByZeroException$rt ??= {
            kind: "class",
            name: "DivideByZeroException",
            fullName: "System.DivideByZeroException",
            namespace: "System",
            ctor: DivideByZeroException,
            base: () => ArithmeticException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new DivideByZeroException(),
            test: (value) => value instanceof DivideByZeroException,
        });
    }
}
