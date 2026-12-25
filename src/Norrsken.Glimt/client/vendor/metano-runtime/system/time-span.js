/**
 * Runtime constructors for `System.TimeSpan` (#673). A `TimeSpan` lowers to a
 * `Temporal.Duration` without calendar units (see `durationFromTicks`); these functions
 * build one from the component and unit arguments .NET's constructors and `FromX` factories
 * take, with their range and argument checks. `new Temporal.Duration(0, 5, 0)` would read its
 * arguments as years, months and weeks, which is why a `TimeSpan` never goes through it.
 */
import { ArgumentException } from "./exceptions/argument-exception.js";
import { ArgumentOutOfRangeException } from "./exceptions/argument-out-of-range-exception.js";
import { OverflowException } from "./exceptions/overflow-exception.js";
import { roundNumber } from "./math.js";
import { durationFromTicks, durationTicks } from "./temporal-helpers.js";
const TICKS_PER_MICROSECOND = 10n;
const TICKS_PER_MILLISECOND = 10000n;
const TICKS_PER_SECOND = 10000000n;
const TICKS_PER_MINUTE = 600000000n;
const TICKS_PER_HOUR = 36000000000n;
const TICKS_PER_DAY = 864000000000n;
/** `TimeSpan.MaxValue.Ticks` and `TimeSpan.MinValue.Ticks`. */
const MAX_TICKS = 9223372036854775807n;
// BigInt("-…"), not a negative literal: bun keeps `-…n` in every bundle (spec 011 FR-043).
const MIN_TICKS = /* @__PURE__ */ BigInt("-9223372036854775808");
/** The most microseconds the component constructor accepts (`TimeSpan.MaxValue` in microseconds). */
const MAX_MICROSECONDS = 922337203685477580n;
const TIME_SPAN_OVERFLOW_MESSAGE = "TimeSpan overflowed because the duration is too long.";
const NOT_A_NUMBER_MESSAGE = "TimeSpan does not accept floating point Not-a-Number values.";
/** `TimeSpan.Zero`. */
export const timeSpanZero = /* @__PURE__ */ durationFromTicks(0n);
/**
 * `new TimeSpan(hours, minutes, seconds)`, `new TimeSpan(days, hours, minutes, seconds)`
 * and the overloads with milliseconds and microseconds: the duration of the sum of the
 * components, each of which may be negative.
 *
 * @throws ArgumentOutOfRangeException when the sum is beyond `TimeSpan.MaxValue` or
 *   `TimeSpan.MinValue`.
 */
export function timeSpanFromParts(days, hours, minutes, seconds, milliseconds = 0, microseconds = 0) {
    const totalSeconds = BigInt(days) * 86400n + BigInt(hours) * 3600n + BigInt(minutes) * 60n + BigInt(seconds);
    const totalMicroseconds = (totalSeconds * 1000n + BigInt(milliseconds)) * 1000n + BigInt(microseconds);
    if (totalMicroseconds > MAX_MICROSECONDS || totalMicroseconds < -MAX_MICROSECONDS) {
        throw new ArgumentOutOfRangeException(null, undefined, TIME_SPAN_OVERFLOW_MESSAGE);
    }
    return durationFromTicks(totalMicroseconds * TICKS_PER_MICROSECOND);
}
/**
 * `ticksPerUnit` ticks per unit times `amount`. A `bigint` (a `long` overload) is exact and
 * throws `ArgumentOutOfRangeException` past the `TimeSpan` range; a `number` (the `double`
 * overload, or an `int` one) is scaled in floating point and truncated toward zero, as .NET
 * does, and throws `ArgumentException` for NaN and `OverflowException` past the range.
 */
function timeSpanFromUnit(amount, ticksPerUnit) {
    if (typeof amount === "bigint") {
        const exact = amount * ticksPerUnit;
        if (exact > MAX_TICKS || exact < MIN_TICKS) {
            throw new ArgumentOutOfRangeException(null, undefined, TIME_SPAN_OVERFLOW_MESSAGE);
        }
        return durationFromTicks(exact);
    }
    if (Number.isNaN(amount)) {
        throw new ArgumentException(NOT_A_NUMBER_MESSAGE);
    }
    const scaled = Math.trunc(amount * Number(ticksPerUnit));
    if (!(scaled >= Number(MIN_TICKS) && scaled < Number(MAX_TICKS))) {
        throw new OverflowException(TIME_SPAN_OVERFLOW_MESSAGE);
    }
    return durationFromTicks(BigInt(scaled));
}
/** `TimeSpan.FromDays(value)`. */
export function timeSpanFromDays(days) {
    return timeSpanFromUnit(days, TICKS_PER_DAY);
}
/** `TimeSpan.FromHours(value)`. */
export function timeSpanFromHours(hours) {
    return timeSpanFromUnit(hours, TICKS_PER_HOUR);
}
/** `TimeSpan.FromMinutes(value)`. */
export function timeSpanFromMinutes(minutes) {
    return timeSpanFromUnit(minutes, TICKS_PER_MINUTE);
}
/** `TimeSpan.FromSeconds(value)`. */
export function timeSpanFromSeconds(seconds) {
    return timeSpanFromUnit(seconds, TICKS_PER_SECOND);
}
/** `TimeSpan.FromMilliseconds(value)`. */
export function timeSpanFromMilliseconds(milliseconds) {
    return timeSpanFromUnit(milliseconds, TICKS_PER_MILLISECOND);
}
/** `TimeSpan.FromMicroseconds(value)`. */
export function timeSpanFromMicroseconds(microseconds) {
    return timeSpanFromUnit(microseconds, TICKS_PER_MICROSECOND);
}
/** Exact Add/Subtract, with the signed 64-bit TimeSpan range check. */
export function addTimeSpan(left, right, subtract = false) {
    const ticks = durationTicks(left) + (subtract ? -durationTicks(right) : durationTicks(right));
    return arithmeticTimeSpan(ticks);
}
export function negateTimeSpan(value) {
    return arithmeticTimeSpan(-durationTicks(value));
}
export function absoluteTimeSpan(value) {
    const ticks = durationTicks(value);
    return arithmeticTimeSpan(ticks < 0n ? -ticks : ticks);
}
/** Multiply/Divide round to the nearest even tick, as Math.Round does in .NET. */
export function scaleTimeSpan(value, factor, divide = false) {
    if (Number.isNaN(factor)) {
        throw new ArgumentException("TimeSpan does not accept floating point Not-a-Number values.", divide ? "divisor" : "factor");
    }
    const ticks = Number(durationTicks(value));
    const scaled = roundNumber(divide ? ticks / factor : ticks * factor);
    if (!Number.isFinite(scaled) || scaled < Number(MIN_TICKS) || scaled > Number(MAX_TICKS)) {
        throw new OverflowException(TIME_SPAN_OVERFLOW_MESSAGE);
    }
    // The rounded double representation of MaxValue is 2^63; .NET returns MaxValue here.
    return durationFromTicks(scaled === Number(MAX_TICKS) ? MAX_TICKS : BigInt(scaled));
}
export function timeSpanRatio(left, right) {
    return Number(durationTicks(left)) / Number(durationTicks(right));
}
function arithmeticTimeSpan(ticks) {
    if (ticks < MIN_TICKS || ticks > MAX_TICKS) {
        throw new OverflowException(TIME_SPAN_OVERFLOW_MESSAGE);
    }
    return durationFromTicks(ticks);
}
