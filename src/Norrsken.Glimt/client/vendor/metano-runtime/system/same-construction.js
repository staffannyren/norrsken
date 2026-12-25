/**
 * Whether `actual` and `expected` name the same construction: the same descriptor, or two
 * built separately whose parts match in turn (a nullable's inner type, a tuple's elements,
 * the type arguments of one collection kind or generic class). A class nested in generic
 * types also matches when either side reads `UnknownType` at a container position: a site
 * where a container's type parameter has no descriptor specializes over `UnknownType`
 * (`Outer<A>.Inner<Int32>` read where `A` is not reified), a distinct memoized identity that
 * still stands for the closed construction (#915). Every other position compares exactly,
 * so FR-008's wildcard on a top-level argument stays with the callers.
 */
export function isSameConstruction(actual, expected) {
    if (actual === expected) {
        return true;
    }
    switch (actual.kind) {
        case "class":
            return (expected.kind === "class" &&
                actual.ctor === expected.ctor &&
                partsMatch(actual.typeArguments, expected.typeArguments, actual.containerArity ?? 0));
        case "collection":
            return (expected.kind === "collection" &&
                actual.collection === expected.collection &&
                actual.ctor === expected.ctor &&
                partsMatch(actual.typeArguments, expected.typeArguments, 0));
        case "tuple":
            return expected.kind === "tuple" && partsMatch(actual.elements, expected.elements, 0);
        case "nullable":
            return expected.kind === "nullable" && isSameConstruction(actual.inner(), expected.inner());
        case "interface":
        case "plainObject":
        case "primitive":
        case "enum":
        case "stringEnum":
        case "array":
        case "union":
        case "delegate":
        case "unknown":
        case "object":
        case "opaque":
            return false;
        default:
            // A new descriptor kind must be placed above: it fails to compile here.
            actual;
            return false;
    }
}
/**
 * An instance's type-argument slot against the arguments a descriptor expects: an absent slot
 * matches anything, and so does an absent entry or `UnknownType` on either side (FR-008's
 * wildcard); otherwise the same descriptor or construction. The rule `specialize` and
 * `closeCollectionClass` both apply to their slots.
 */
export function slotMatches(slot, expectedArguments) {
    return (slot === undefined ||
        expectedArguments.every((expected, position) => slotEntryMatches(slot[position], expected)));
}
function slotEntryMatches(actual, expected) {
    return (
    // The fast path: no call into isSameConstruction for the common, identical entry.
    actual === expected ||
        actual === undefined ||
        actual.kind === "unknown" ||
        expected.kind === "unknown" ||
        isSameConstruction(actual, expected));
}
/**
 * Both lists present, as long as each other, and equal position by position: exactly, or
 * with `UnknownType` standing for anything in the first `containerPositions` positions.
 */
function partsMatch(actualParts, expectedParts, containerPositions) {
    if (actualParts === undefined ||
        expectedParts === undefined ||
        actualParts.length !== expectedParts.length) {
        return false;
    }
    for (let position = 0; position < actualParts.length; position++) {
        const actual = actualParts[position];
        const expected = expectedParts[position];
        if (actual === undefined ||
            expected === undefined ||
            !isSamePart(actual, expected, position < containerPositions)) {
            return false;
        }
    }
    return true;
}
function isSamePart(actual, expected, isContainerPosition) {
    return ((isContainerPosition && (actual.kind === "unknown" || expected.kind === "unknown")) ||
        isSameConstruction(actual, expected));
}
