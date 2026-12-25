import { hasPlainPrototype } from "./constructor-descriptor.js";
import { memoNodeFor } from "../identity-memo.js";
let memo;
/**
 * The interface descriptor with extra `[PlainObject]` implementers (a package that declares a
 * plain object implementing an interface of another package). Memoized on the identity of the
 * interface and of each implementer. Class instances still match the ORIGINAL interface
 * identity; only the plain-object fallback sees the added implementers.
 */
export function withImplementers(iface, implementers) {
    memo ??= {};
    const node = memoNodeFor(memo, [iface, ...implementers]);
    node.value ??= {
        ...iface,
        plainImplementers: [...iface.plainImplementers, ...implementers.map((plain) => () => plain)],
        test: (value) => iface.test(value) ||
            (value !== null &&
                typeof value === "object" &&
                hasPlainPrototype(value) &&
                implementers.some((plain) => plain.test(value))),
    };
    return node.value;
}
