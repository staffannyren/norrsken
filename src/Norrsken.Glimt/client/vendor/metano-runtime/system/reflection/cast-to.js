import { ownRuntimeType } from "./constructor-descriptor.js";
import { invalidCast } from "./invalid-cast.js";
import { unboxForCast } from "./unbox-for-cast.js";
/**
 * Mirrors a C# explicit reference conversion `(T)value`: `null` passes, as C# lets a null
 * reference through, and a value that is not a `T` throws the `InvalidCastException` .NET
 * throws. The target is a runtime type descriptor (tested by `isType`) or a class (tested by
 * `instanceof`); the compiler passes the target type as the type argument, so the result is
 * typed. A box of the target type is unwrapped once, so `(Color)o` yields the raw enum; an
 * enum box also unboxes to its underlying integral type and to another enum with the same
 * underlying type, as the CLR does (see {@link unboxForCast}). A cast to a type with neither
 * (a type parameter) is only a TypeScript assertion and does not come here.
 */
export function castTo(value, type) {
    if (value == null) {
        return value;
    }
    if (typeof type === "function") {
        return castToClass(value, type);
    }
    const candidate = unboxForCast(value, type);
    if (type.test(candidate)) {
        return candidate;
    }
    throw invalidCast(value, type.fullName);
}
function castToClass(value, type) {
    if (value instanceof type) {
        return value;
    }
    throw invalidCast(value, ownRuntimeType(type)?.fullName ?? type.name, false);
}
