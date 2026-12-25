import { NotSupportedException } from "./exceptions/not-supported-exception.js";
/** Sized generic arrays follow default(T), without aliasing mutable struct or tuple slots. */
export function arrayWithDefaults(length, type) {
    const values = new Array(length);
    if (length === 0) {
        return values;
    }
    if (type.kind === "unknown" || type.kind === "opaque") {
        throw new NotSupportedException("Array element type has no reified default.");
    }
    if (type.kind === "tuple" || (type.kind === "class" && type.isValueType)) {
        if (type.default === undefined) {
            throw new NotSupportedException("Array element type has no reified default.");
        }
        for (let index = 0; index < length; index++) {
            values[index] = (type.default() ?? null);
        }
        return values;
    }
    return values.fill((type.default?.() ?? null));
}
