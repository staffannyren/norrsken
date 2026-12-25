import { isDecimal } from "../../type-checking/index.js";
import { Decimal } from "../decimal.js";
const decimalZero = () => new Decimal(0);
/**
 * `DecimalType` with `default` and `create` factories, kept in its own module
 * so `castTo`, `isType`, and `getRuntimeType` do not import `decimal.js`.
 */
export const DecimalDefaultType = {
    kind: "primitive",
    name: "Decimal",
    fullName: "System.Decimal",
    namespace: "System",
    primitive: "Decimal",
    test: isDecimal,
    default: decimalZero,
    create: decimalZero,
};
