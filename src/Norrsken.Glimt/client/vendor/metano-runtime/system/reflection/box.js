import { boxedText } from "./boxed-text.js";
/**
 * A C# boxing conversion of an enum or `[InlineWrapper]` value (spec 011 FR-050): the raw value
 * plus the descriptor that lets `GetType()`, `ToString()` and `Equals` answer as .NET does for
 * an `object`. Generic instantiations, plain numbers, strings and booleans are never boxed.
 */
export class Boxed {
    value;
    type;
    $boxed = true;
    constructor(value, type) {
        this.value = value;
        this.type = type;
    }
    toString() {
        return boxedText(this.value, this.type);
    }
    valueOf() {
        return this.value;
    }
    toJSON() {
        return this.value;
    }
}
/** Boxes `value` as an instance of `type`: `object o = Color.Red` is `box(Color.Red, Color$runtimeType)`. */
export function box(value, type) {
    return new Boxed(value, type);
}
/** Boxes a nullable operand, evaluating it once: `null` stays `null`. */
export function boxNullable(value, type) {
    return value === null ? null : box(value, type);
}
