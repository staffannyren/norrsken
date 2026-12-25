/**
 * Runtime helper for C#'s integer division. The compiler lowers `/` and `/=` over
 * integral operands (`int`, `long`, `uint`, `short`, `byte`, `char`, …) to
 * {@link intDiv}, because JavaScript's `/` is always floating-point: `7 / 2` is `3.5`,
 * where C# gives `3`.
 */
import { DivideByZeroException } from "./exceptions/divide-by-zero-exception.js";
import { OverflowException } from "./exceptions/overflow-exception.js";
const INT32_MIN = -2147483648;
export function intDiv(dividend, divisor) {
    if (dividend == null || divisor == null) {
        return null;
    }
    requireInt32Division(dividend, divisor);
    // C# integers have no negative zero: `+ 0` turns the `-0` of `-1 / 3` into `0`.
    return Math.trunc(dividend / divisor) + 0;
}
export function intRem(dividend, divisor) {
    if (dividend == null || divisor == null) {
        return null;
    }
    requireInt32Division(dividend, divisor);
    // `+ 0` turns the `-0` of `-4 % 2` into `0`.
    return (dividend % divisor) + 0;
}
/** Throws what .NET throws for an `int` `/` or `%`: a zero divisor, or `int.MinValue` by `-1`. */
function requireInt32Division(dividend, divisor) {
    if (divisor === 0) {
        throw new DivideByZeroException();
    }
    if (dividend === INT32_MIN && divisor === -1) {
        throw new OverflowException();
    }
}
