import { specializeCollection } from "../reflection/specialize-collection.js";
import { ConcurrentDictionary } from "./concurrent-dictionary.js";
import { Dictionary } from "./dictionary.js";
import { HashSet } from "./hash-set.js";
import { ImmutableArray } from "./immutable-array.js";
import { ImmutableDictionary } from "./immutable-dictionary.js";
import { ImmutableHashSet } from "./immutable-hash-set.js";
import { ImmutableList } from "./immutable-list.js";
import { ImmutableListBuilder } from "./immutable-list-builder.js";
import { ImmutableArrayBuilder } from "./immutable-array-builder.js";
import { ImmutableHashSetBuilder } from "./immutable-hash-set-builder.js";
import { ImmutableDictionaryBuilder } from "./immutable-dictionary-builder.js";
import { List } from "./list.js";
import { Queue } from "./queue.js";
import { ReadOnlyList } from "./read-only-list.js";
import { SortedDictionary } from "./sorted-dictionary.js";
import { SortedList } from "./sorted-list.js";
import { SortedSet } from "./sorted-set.js";
import { Stack } from "./stack.js";
/**
 * `open` closed over `typeArguments`, typed as the descriptor of `C`. The one cast of the
 * factories: type arguments are erased at run time, so one open descriptor (typed for
 * `unknown` arguments) describes `C` for every argument; the closed descriptor's `test`
 * is what tells two specializations apart.
 */
function closed(open, typeArguments) {
    if (open.kind !== "collection") {
        throw new TypeError("A collection factory requires a collection descriptor.");
    }
    return specializeCollection(open, typeArguments);
}
export function listType(element) {
    return closed(List.$runtimeType, [element]);
}
export function immutableListBuilderType(element) {
    return closed(ImmutableListBuilder.$runtimeType, [element]);
}
export function immutableArrayBuilderType(element) {
    return closed(ImmutableArrayBuilder.$runtimeType, [element]);
}
export function immutableHashSetBuilderType(element) {
    return closed(ImmutableHashSetBuilder.$runtimeType, [element]);
}
export function immutableDictionaryBuilderType(key, value) {
    return closed(ImmutableDictionaryBuilder.$runtimeType, [
        key,
        value,
    ]);
}
export function dictionaryType(key, value) {
    return closed(Dictionary.$runtimeType, [key, value]);
}
export function hashSetType(element) {
    return closed(HashSet.$runtimeType, [element]);
}
export function queueType(element) {
    return closed(Queue.$runtimeType, [element]);
}
export function stackType(element) {
    return closed(Stack.$runtimeType, [element]);
}
export function immutableListType(element) {
    return closed(ImmutableList.$runtimeType, [element]);
}
export function immutableArrayType(element) {
    return closed(ImmutableArray.$runtimeType, [element]);
}
export function immutableHashSetType(element) {
    return closed(ImmutableHashSet.$runtimeType, [element]);
}
export function immutableDictionaryType(key, value) {
    return closed(ImmutableDictionary.$runtimeType, [key, value]);
}
export function readOnlyListType(element) {
    return closed(ReadOnlyList.$runtimeType, [element]);
}
export function concurrentDictionaryType(key, value) {
    return closed(ConcurrentDictionary.$runtimeType, [key, value]);
}
export function sortedSetType(element) {
    return closed(SortedSet.$runtimeType, [element]);
}
export function sortedDictionaryType(key, value) {
    return closed(SortedDictionary.$runtimeType, [key, value]);
}
export function sortedListType(key, value) {
    return closed(SortedList.$runtimeType, [key, value]);
}
export function iListType(element) {
    return closed(openInterface("IList"), [element]);
}
export function iCollectionType(element) {
    return closed(openInterface("ICollection"), [element]);
}
export function iReadOnlyListType(element) {
    return closed(openInterface("IReadOnlyList"), [element]);
}
export function iReadOnlyCollectionType(element) {
    return closed(openInterface("IReadOnlyCollection"), [element]);
}
export function iDictionaryType(key, value) {
    return closed(openInterface("IDictionary"), [key, value]);
}
export function iReadOnlyDictionaryType(key, value) {
    return closed(openInterface("IReadOnlyDictionary"), [key, value]);
}
export function iSetType(element) {
    return closed(openInterface("ISet"), [element]);
}
export function iReadOnlySetType(element) {
    return closed(openInterface("IReadOnlySet"), [element]);
}
export function iImmutableListType(element) {
    return closed(openInterface("IImmutableList"), [element]);
}
export function iImmutableSetType(element) {
    return closed(openInterface("IImmutableSet"), [element]);
}
export function iImmutableDictionaryType(key, value) {
    return closed(openInterface("IImmutableDictionary"), [key, value]);
}
/** Covariant (`out T`) parameters: the read-only list and collection interfaces. */
const VARIANCE = {
    IList: ["invariant"],
    ICollection: ["invariant"],
    IReadOnlyList: ["covariant"],
    IReadOnlyCollection: ["covariant"],
    IDictionary: ["invariant", "invariant"],
    IReadOnlyDictionary: ["invariant", "invariant"],
    ISet: ["invariant"],
    IReadOnlySet: ["invariant"],
    IImmutableList: ["invariant"],
    IImmutableSet: ["invariant"],
    IImmutableDictionary: ["invariant", "invariant"],
};
const INTERFACE_BASES = {
    IList: [{ collection: "ICollection", arguments: [0] }],
    IReadOnlyList: [{ collection: "IReadOnlyCollection", arguments: [0] }],
    ISet: [{ collection: "ICollection", arguments: [0] }],
    IReadOnlySet: [{ collection: "IReadOnlyCollection", arguments: [0] }],
    IDictionary: [{ collection: "ICollection", arguments: null }],
    IReadOnlyDictionary: [{ collection: "IReadOnlyCollection", arguments: null }],
    IImmutableList: [
        { collection: "IReadOnlyList", arguments: [0] },
        { collection: "IReadOnlyCollection", arguments: [0] },
    ],
    IImmutableSet: [
        { collection: "IReadOnlySet", arguments: [0] },
        { collection: "IReadOnlyCollection", arguments: [0] },
    ],
    IImmutableDictionary: [
        { collection: "IReadOnlyDictionary", arguments: [0, 1] },
        { collection: "IReadOnlyCollection", arguments: null },
    ],
};
let openInterfaces;
/** The open descriptor of a collection interface: a data literal, built on first use. */
function openInterface(kind) {
    openInterfaces ??= {};
    const known = openInterfaces[kind];
    if (known !== undefined) {
        return known;
    }
    const namespace = kind.startsWith("IImmutable")
        ? "System.Collections.Immutable"
        : "System.Collections.Generic";
    const interfaces = INTERFACE_BASES[kind];
    const created = {
        kind: "collection",
        collection: kind,
        name: kind,
        fullName: `${namespace}.${kind}`,
        namespace,
        typeArguments: [],
        variance: VARIANCE[kind],
        ...(interfaces !== undefined ? { interfaces } : {}),
        test: (_value) => true,
    };
    openInterfaces[kind] = created;
    return created;
}
