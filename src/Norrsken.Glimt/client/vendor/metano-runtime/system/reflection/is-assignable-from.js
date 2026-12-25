import { isSameConstruction } from "../same-construction.js";
import { listsInterface } from "./implements-interface.js";
/**
 * `Type.IsAssignableFrom`: whether a value of `source` can be stored in a `target`. It reads
 * the descriptors' data: class `base` chains, `interfaces` and `baseInterfaces` (transitively),
 * type arguments of a specialization, collection classes/interfaces, and nullable wrappers.
 */
export function isAssignableFrom(target, source) {
    if (target === source || target.kind === "unknown" || target.kind === "object") {
        return true;
    }
    if (target.kind === "nullable") {
        return isAssignableFrom(target.inner(), source.kind === "nullable" ? source.inner() : source);
    }
    if (target.kind === "class") {
        return source.kind === "class" && inheritsClass(source, target);
    }
    if (target.kind === "interface") {
        return implementsInterfaceType(source, target);
    }
    if (target.kind === "collection") {
        return source.kind === "collection" && isCollectionAssignable(target, source);
    }
    return false;
}
/**
 * Whether a value of `type` is a C# reference type: variance needs a reference conversion,
 * so `List<int>` is not an `IReadOnlyList<object>` and `List<string>` is. Value types such
 * as `TupleType` (`ValueTuple`) and `ImmutableArray` return `false`.
 */
export function isReferenceType(type) {
    switch (type.kind) {
        case "primitive":
            return type.primitive === "String";
        case "class":
            return !type.isValueType;
        case "collection":
            return type.collection !== "ImmutableArray";
        case "interface":
        case "plainObject":
        case "array":
        case "delegate":
        case "object":
            return true;
        case "tuple":
        case "opaque":
        case "nullable":
        case "enum":
        case "stringEnum":
        case "unknown":
        case "union":
            return false;
        default: {
            const unhandled = type;
            return unhandled;
        }
    }
}
function isCollectionAssignable(target, source) {
    if (target.ctor !== undefined) {
        if (source.ctor === undefined ||
            (source.ctor !== target.ctor && !(source.ctor.prototype instanceof target.ctor))) {
            return false;
        }
        return matchCollectionArguments(target, source.typeArguments, null);
    }
    if (source.collection === target.collection) {
        return matchCollectionArguments(target, source.typeArguments, null);
    }
    const entry = source.interfaces?.find((candidate) => candidate.collection === target.collection);
    if (entry === undefined) {
        return false;
    }
    return entry.arguments === null
        ? target.typeArguments.length === 0
        : matchCollectionArguments(target, source.typeArguments, entry.arguments);
}
function matchCollectionArguments(target, sourceArguments, mapping) {
    if (target.typeArguments.length === 0) {
        return true;
    }
    if (sourceArguments.length === 0) {
        return true;
    }
    return target.typeArguments.every((expected, position) => {
        const sourceIndex = mapping === null ? position : (mapping[position] ?? -1);
        const actual = sourceArguments[sourceIndex];
        if (actual === undefined || actual.kind === "unknown" || expected.kind === "unknown") {
            return true;
        }
        return (isSameConstruction(actual, expected) ||
            (target.variance[position] === "covariant" &&
                isReferenceType(actual) &&
                isAssignableFrom(expected, actual)));
    });
}
function inheritsClass(source, target) {
    for (let current = source; current; current = current.base?.()) {
        if (isSameConstruction(current, target)) {
            return true;
        }
    }
    return false;
}
function implementsInterfaceType(source, target) {
    if (source.kind === "interface") {
        return listsInterface([() => source], target);
    }
    for (let current = source.kind === "class" ? source : undefined; current; current = current.base?.()) {
        if (listsInterface(current.interfaces, target)) {
            return true;
        }
    }
    return false;
}
