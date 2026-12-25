import { memoNodeFor } from "../identity-memo.js";
import { slotMatches } from "../same-construction.js";
import { UnknownType } from "./well-known-types.js";
let memo;
/**
 * A closed specialization of an open generic class descriptor (`Box<Int32>`). Memoized on the
 * identity of the open type and of each argument. Checks the instance's `open.slot` when
 * declared and forwards the arguments to `open.default` and `open.create` when present.
 *
 * A class nested in generic types takes their arguments first (`Outer<Int32>.Inner<String>`
 * is `[Int32, String]`, `open.containerArity` counting the containers'), and its name shows
 * only its own. A slot holds only a class's own arguments, so for a slotted class the
 * containers' positions read `UnknownType` and an instance's slot (`getRuntimeType`) closes
 * the same descriptor as the full list does. The compiler's side of this rule:
 * `CarriesContainerArguments` (the arguments a default value is built over) and
 * `IrToTsClassEmitter.SlotTypeArguments` (the slot an instance carries).
 *
 * A memo hit costs one lookup. Only a miss shapes the arguments to the descriptor
 * ({@link shapedArguments}), so every argument list that means one construction names one
 * descriptor, even when the call site and the descriptor come from compilers that disagree on
 * whether the containers' arguments are written (`contracts/runtime-types.md`,
 * "Compatibility").
 */
export function specialize(open, args) {
    const root = (memo ??= {});
    const asGiven = memoNodeFor(root, [open, ...args]);
    return (asGiven.value ??= canonicalSpecialization(root, asGiven, open, args));
}
function canonicalSpecialization(root, asGiven, open, args) {
    const shaped = shapedArguments(open, args);
    const node = shaped === args ? asGiven : memoNodeFor(root, [open, ...shaped]);
    return (node.value ??= closeOver(open, shaped));
}
function closeOver(open, closedArgs) {
    const own = closedArgs.slice(open.containerArity ?? 0);
    const { default: makeDefault, create, slot } = open;
    return {
        ...open,
        name: withArguments(open.name, own.map((arg) => arg.name)),
        fullName: withArguments(open.fullName, own.map((arg) => arg.fullName)),
        typeArguments: closedArgs,
        ...(makeDefault !== undefined ? { default: () => makeDefault(closedArgs) } : {}),
        ...(create !== undefined ? { create: () => create(closedArgs) } : {}),
        test: (value) => open.test(value) &&
            (slot === undefined ||
                slotMatches(value[slot], own)),
    };
}
/**
 * `args` in the descriptor's own shape: the containers' arguments first, `UnknownType` for
 * the ones a slot does not hold. The version reconciliation comes first
 * ({@link withoutArgumentsUnknownToDescriptor}, {@link withContainerPlaceholders}), then the
 * slot erasure ({@link erasedForSlot}). Returns `args` itself when nothing changes.
 */
function shapedArguments(open, args) {
    const containerArity = open.containerArity ?? 0;
    const declaredArity = open.typeParameters.length;
    if (containerArity === 0) {
        return withoutArgumentsUnknownToDescriptor(args, declaredArity);
    }
    const padded = withContainerPlaceholders(args, containerArity, declaredArity);
    return open.slot === undefined ? padded : erasedForSlot(padded, containerArity);
}
/**
 * Cross-version shim, a descriptor generated before #915 (no `containerArity`, its own
 * parameters only) called by a call site generated since, which writes the containers'
 * arguments first: drops the leading arguments the descriptor does not know. A descriptor that
 * declares no parameters has nothing to reconcile. See "Compatibility" in
 * `specs/011-runtime-collections-and-types/contracts/runtime-types.md`; removable once
 * libraries generated before #915 are no longer supported.
 */
function withoutArgumentsUnknownToDescriptor(args, declaredArity) {
    return declaredArity > 0 && args.length > declaredArity
        ? args.slice(args.length - declaredArity)
        : args;
}
/**
 * Cross-version shim, a descriptor generated since #915 called by a call site generated
 * before (or by an instance's slot), which gives only the class's own arguments: puts
 * `UnknownType` at the containers' positions. See "Compatibility" in
 * `specs/011-runtime-collections-and-types/contracts/runtime-types.md`; removable together
 * with {@link withoutArgumentsUnknownToDescriptor}.
 */
function withContainerPlaceholders(args, containerArity, declaredArity) {
    return args.length === declaredArity - containerArity
        ? [...new Array(containerArity).fill(UnknownType), ...args]
        : args;
}
/** A slotted class's slot holds only its own arguments: the containers' positions read `UnknownType`. */
function erasedForSlot(args, containerArity) {
    return args.map((arg, position) => (position < containerArity ? UnknownType : arg));
}
/** `name<arg,...>`, or `name` alone for a class with no type arguments of its own. */
function withArguments(name, args) {
    return args.length === 0 ? name : `${name}<${args.join(",")}>`;
}
