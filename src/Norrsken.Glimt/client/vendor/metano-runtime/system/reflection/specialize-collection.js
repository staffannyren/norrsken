import { memoNodeFor } from "../identity-memo.js";
import { isAssignableFrom, isReferenceType } from "./is-assignable-from.js";
import { isSameConstruction } from "../same-construction.js";
let memo;
/**
 * A closed collection descriptor (`List<String>`) from an open one (a class's
 * `$runtimeType` literal or an interface literal), memoized on the identity of the
 * open descriptor and of each argument, so `listType(StringType) === listType(StringType)`
 * and `getRuntimeType` answers the same object (spec 011 FR-008, D30). A class kind
 * closes through its own `closeFor` (the memo `getRuntimeType` shares); an
 * interface kind tests nominally through the class literals' `interfaces`, with
 * assignability for a covariant parameter.
 */
export function specializeCollection(open, typeArguments) {
    if (open.closeFor !== undefined) {
        // A class kind closes through its own memo (the one getRuntimeType reaches), given a
        // carrier object holding the slot its instances carry.
        return open.closeFor({ [`$typeArguments$${open.collection}`]: typeArguments });
    }
    memo ??= {};
    const node = memoNodeFor(memo, [open, ...typeArguments]);
    node.value ??= {
        ...open,
        name: `${open.name}<${typeArguments.map((argument) => argument.name).join(",")}>`,
        fullName: `${open.fullName}<${typeArguments.map((argument) => argument.fullName).join(",")}>`,
        typeArguments,
        test: (value) => matchesCollection(value, open, typeArguments),
    };
    return node.value;
}
/**
 * An interface kind: nominal through the nearest own collection descriptor's
 * `interfaces` entries, then the slot mapped to the interface's arguments.
 */
function matchesCollection(value, open, typeArguments) {
    const found = implementedEntry(value, open.collection);
    return (found !== undefined &&
        argumentsMatch(slotOf(value, found.owner), found.entry.arguments, open, typeArguments));
}
function slotOf(value, collection) {
    const direct = value[`$typeArguments$${collection}`];
    if (direct !== undefined ||
        (collection !== "KeyCollection" && collection !== "ValueCollection")) {
        return direct;
    }
    const source = value._source;
    if (source === undefined) {
        return undefined;
    }
    const sourceDescriptor = source.constructor?.$runtimeType;
    const sourceCollection = sourceDescriptor?.kind === "collection" ? sourceDescriptor.collection : "Dictionary";
    const sourceSlot = (source[`$typeArguments$${sourceCollection}`] ??
        source.$typeArguments$Dictionary);
    if (sourceSlot === undefined) {
        return undefined;
    }
    const element = sourceSlot[collection === "KeyCollection" ? 0 : 1];
    return element === undefined ? undefined : [element];
}
/**
 * Each tested argument against the slot entry the mapping names: the same construction
 * (`isSameConstruction`), or assignability for a covariant parameter; an absent slot, a
 * `null` mapping or `UnknownType` on either side matches anything (FR-008's wildcard).
 */
function argumentsMatch(slot, mapping, open, typeArguments) {
    if (slot === undefined || mapping === null) {
        return true;
    }
    return typeArguments.every((expected, position) => {
        const actual = slot[mapping[position] ?? -1];
        if (actual === undefined || actual.kind === "unknown" || expected.kind === "unknown") {
            return true;
        }
        return (isSameConstruction(actual, expected) ||
            (open.variance[position] === "covariant" &&
                isReferenceType(actual) &&
                isAssignableFrom(expected, actual)));
    });
}
/** The `interfaces` entry naming `collection` on the nearest own collection descriptor. */
function implementedEntry(value, collection) {
    if (value === null || typeof value !== "object") {
        return undefined;
    }
    for (let current = value.constructor; typeof current === "function"; current = Object.getPrototypeOf(current)) {
        const descriptor = Object.hasOwn(current, "$runtimeType")
            ? current.$runtimeType
            : undefined;
        if (descriptor?.kind === "collection") {
            const entry = descriptor.interfaces?.find((candidate) => candidate.collection === collection);
            return entry === undefined ? undefined : { owner: descriptor.collection, entry };
        }
    }
    return undefined;
}
