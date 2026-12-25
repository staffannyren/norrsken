import { NullReferenceException } from "../exceptions/null-reference-exception.js";
import { hasPlainPrototype, ownRuntimeTypeOf } from "./constructor-descriptor.js";
import { isBoxed } from "./is-boxed.js";
import { getNumberType } from "./get-number-type.js";
import { BigIntegerType, BooleanType, DecimalType, Int64Type, StringType, UInt64Type, } from "./primitive-types.js";
import { specialize } from "./specialize.js";
import { toStringTag } from "./to-string-tag.js";
import { DateOnlyType, DateTimeOffsetType, DateTimeType, TimeOnlyType, TimeSpanType, } from "./temporal-types.js";
import { ArrayType, DelegateType, ObjectType } from "./well-known-types.js";
import { isDecimal, isInt64, isUInt64 } from "../../type-checking/index.js";
let anonymousTypes;
/** C# `value.GetType()`: the runtime descriptor of a value; `null` and `undefined` throw. */
export function getRuntimeType(value) {
    if (value === null || value === undefined) {
        throw new NullReferenceException();
    }
    if (isBoxed(value)) {
        return value.type;
    }
    switch (typeof value) {
        case "number":
            return getNumberType(value);
        case "bigint":
            return getBigIntType(value);
        case "string":
            return StringType;
        case "boolean":
            return BooleanType;
        case "function":
            return DelegateType;
        default:
            return getObjectType(value);
    }
}
function getBigIntType(value) {
    if (isInt64(value)) {
        return Int64Type;
    }
    return isUInt64(value) ? UInt64Type : BigIntegerType;
}
function getObjectType(value) {
    return (getDecimalType(value) ??
        getTaggedType(toStringTag(value)) ??
        (Array.isArray(value) ? ArrayType : undefined) ??
        closedFor(value, ownRuntimeTypeOf(value)) ??
        (hasPlainPrototype(value) ? ObjectType : getAnonymousType(value)));
}
/**
 * A runtime collection's or reified generic class's descriptor closed over the instance's
 * type-argument slot (FR-008, FR-024). A slot holds a class's own type arguments only: of a
 * class nested in generic types, `specialize` pads the containers' positions.
 */
function closedFor(value, own) {
    if (own?.kind === "class" && own.slot !== undefined) {
        const slot = value[own.slot];
        return slot !== undefined ? specialize(own, slot) : own;
    }
    return (own?.closeFor?.(value) ?? own);
}
function getDecimalType(value) {
    return isDecimal(value) ? DecimalType : undefined;
}
/** Temporal values, recognized by their `Symbol.toStringTag`. */
function getTaggedType(tag) {
    switch (tag) {
        case "[object Temporal.PlainDateTime]":
            return DateTimeType;
        case "[object Temporal.ZonedDateTime]":
            return DateTimeOffsetType;
        case "[object Temporal.PlainDate]":
            return DateOnlyType;
        case "[object Temporal.PlainTime]":
            return TimeOnlyType;
        case "[object Temporal.Duration]":
            return TimeSpanType;
        default:
            return undefined;
    }
}
/** A class the compiler never described: a descriptor named by its constructor, one per constructor. */
function getAnonymousType(value) {
    const found = value.constructor;
    if (typeof found !== "function") {
        return ObjectType;
    }
    anonymousTypes ??= new WeakMap();
    const ctor = found;
    const known = anonymousTypes.get(ctor);
    if (known !== undefined) {
        return known;
    }
    const created = {
        kind: "class",
        name: ctor.name,
        fullName: ctor.name,
        namespace: "",
        ctor,
        interfaces: [],
        typeParameters: [],
        isAbstract: false,
        isValueType: false,
        test: (candidate) => candidate instanceof ctor,
    };
    anonymousTypes.set(ctor, created);
    return created;
}
