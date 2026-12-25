import { slotMatches } from "../same-construction.js";
import { memoNodeFor } from "../identity-memo.js";
let memo;
let empties;
/**
 * Immutable factory rules (correct type wins over reference identity):
 * R1: known equal source/destination slots reuse; R2: known destinations copy unknown/different sources.
 * R3: absent/UnknownType destinations reuse source slots (subject to comparer compatibility).
 * R4: slotted Empty/Clear is per-descriptor; unslotted empty factories share the untyped singleton.
 * R5: empty versions never own an append tip. Known means every argument is present and not UnknownType.
 */
export function canReuseCollectionTypeArguments(source, destination) {
    return (!destination ||
        destination.some((argument) => argument.kind === "unknown") ||
        (!!source &&
            source.length === destination.length &&
            source.every((argument, index) => argument.kind !== "unknown" && argument === destination[index])));
}
/** When comparer changes force a copy, unresolved destinations still retain known source slots. */
export function collectionCopyTypeArguments(source, destination) {
    return !destination || destination.some((argument) => argument.kind === "unknown")
        ? (source ?? destination ?? undefined)
        : destination;
}
/** A closed generic's empty singleton, keyed by the same descriptor identities as its slot. */
export function emptyCollectionFor(open, typeArguments, create) {
    empties ??= {};
    const node = memoNodeFor(empties, [open, ...typeArguments]);
    node.value ??= create();
    // The open descriptor and argument identities uniquely name this closed collection type.
    return node.value;
}
/**
 * `open` closed over the `$typeArguments$<Class>` slot `instance` carries, or `open`
 * itself when it carries none (the wildcard of FR-008).
 */
export function closeCollectionFor(open, instance) {
    const slot = instance[`$typeArguments$${open.collection}`];
    return slot === undefined ? open : closeCollectionClass(open, slot);
}
/**
 * Class kinds are invariant, so the closed test is `instanceof` plus a construction compare
 * (`slotMatches`) against the instance's `$typeArguments$<Class>` slot, an absent slot
 * or `UnknownType` on either side matching anything.
 */
export function closeCollectionClass(open, typeArguments) {
    memo ??= {};
    const node = memoNodeFor(memo, [open, ...typeArguments]);
    node.value ??= {
        ...open,
        name: `${open.name}<${typeArguments.map((argument) => argument.name).join(",")}>`,
        fullName: `${open.fullName}<${typeArguments.map((argument) => argument.fullName).join(",")}>`,
        typeArguments,
        test: (value) => open.ctor !== undefined &&
            value instanceof open.ctor &&
            slotMatches(value[`$typeArguments$${open.collection}`], typeArguments),
    };
    return node.value;
}
