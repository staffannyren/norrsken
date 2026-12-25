import { formatBoolean } from "./boolean-format.js";
import { formatDouble } from "./double-format.js";
import { NullReferenceException } from "./exceptions/null-reference-exception.js";
import { boxedText } from "./reflection/boxed-text.js";
import { isBoxed } from "./reflection/is-boxed.js";
import { toStringTag } from "./reflection/to-string-tag.js";
import { formatTimeSpan } from "./time-span-format.js";
const decimalScales = /* @__PURE__ */ new WeakMap();
/** Literal/parse presentation metadata; never changes native numeric coercion or hashing. */
export function withDecimalScale(value, scale) {
    decimalScales.set(value, scale);
    return value;
}
/** Default text at an erased object/type-parameter site; null concatenates as empty text. */
export function formatText(value) {
    if (value == null) {
        return "";
    }
    if (typeof value === "boolean") {
        return formatBoolean(value);
    }
    if (typeof value === "number") {
        return formatDouble(value);
    }
    const tag = toStringTag(value);
    if (tag === "[object Decimal]") {
        const decimal = value;
        return decimal.toFixed(Math.max(decimalScales.get(decimal) ?? 0, decimal.decimalPlaces() || 0));
    }
    if (tag === "[object Temporal.Duration]") {
        return formatTimeSpan(value);
    }
    return String(value);
}
/** An explicit object.ToString() still dereferences its receiver. */
export function objectText(value) {
    if (value == null) {
        throw new NullReferenceException();
    }
    return formatText(value);
}
/** Typed enum text uses the same descriptor formatter as a boxed enum. */
export function enumText(value, type) {
    return value == null ? "" : boxedText(isBoxed(value) ? value.value : value, type);
}
/** ValueTuple.ToString(): elements separated by comma-space, enclosed in parentheses. */
export function formatTuple(value) {
    if (value == null) {
        return "";
    }
    return `(${value.map((item) => (Array.isArray(item) ? formatTuple(item) : formatText(item))).join(", ")})`;
}
