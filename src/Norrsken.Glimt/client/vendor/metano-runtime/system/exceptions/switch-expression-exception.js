import { InvalidOperationException } from "./invalid-operation-exception.js";
/** The message of `System.Runtime.CompilerServices.SwitchExpressionException` on .NET. */
const SWITCH_EXPRESSION_EXCEPTION_MESSAGE = "Non-exhaustive switch expression failed to match its input.";
let SwitchExpressionException$rt;
/**
 * Mirrors `System.Runtime.CompilerServices.SwitchExpressionException`: a switch
 * expression no arm matched. The unmatched value comes first, as in .NET's
 * `SwitchExpressionException(unmatchedValue)` and like the other value-carrying
 * classes (`ArgumentOutOfRangeException`); when it is not `null` the message
 * names it on a new line as .NET does (`Unmatched value was 5.`, formatted with
 * JavaScript's `String`).
 */
export class SwitchExpressionException extends InvalidOperationException {
    name = "SwitchExpressionException";
    unmatchedValue;
    constructor(unmatchedValue, message, innerException) {
        super(withUnmatchedValue(message ?? SWITCH_EXPRESSION_EXCEPTION_MESSAGE, unmatchedValue), innerException);
        this.unmatchedValue = unmatchedValue ?? null;
    }
    get $typeNamespace() {
        return "System.Runtime.CompilerServices";
    }
    /**
     * The runtime type descriptor of `System.Runtime.CompilerServices.SwitchExpressionException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (SwitchExpressionException$rt ??= {
            kind: "class",
            name: "SwitchExpressionException",
            fullName: "System.Runtime.CompilerServices.SwitchExpressionException",
            namespace: "System.Runtime.CompilerServices",
            ctor: SwitchExpressionException,
            base: () => InvalidOperationException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new SwitchExpressionException(),
            test: (value) => value instanceof SwitchExpressionException,
        });
    }
}
/** `message` followed by .NET's `\nUnmatched value was <value>.` line when the value is not `null`. */
function withUnmatchedValue(message, unmatchedValue) {
    return unmatchedValue == null
        ? message
        : `${message}\nUnmatched value was ${String(unmatchedValue)}.`;
}
