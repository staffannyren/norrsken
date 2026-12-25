import { ArgumentOutOfRangeException } from "./exceptions/argument-out-of-range-exception.js";
import { durationTicks, plainDateTimeTicks } from "./temporal-helpers.js";
const TICKS_PER_DAY = 864000000000n;
const TICKS_PER_HOUR = 36000000000n;
const MAX_DATE_TIME_TICKS = 3155378975999999999n;
const UNIX_EPOCH_TICKS = 621355968000000000n;
const MAX_INT64 = 9223372036854775807n;
// BigInt("-…"), not a negative literal: bun keeps `-…n` in every bundle (spec 011 FR-043).
const MIN_INT64 = /* @__PURE__ */ BigInt("-9223372036854775808");
const DATE_ARITHMETIC_MESSAGE = "The added or subtracted value results in an un-representable DateTime.";
/** Calendar arithmetic clamps month ends as .NET does, but never admits year 0 or 10000. */
export function addCalendarUnits(value, amount, unit) {
    const limit = unit === "months" ? 120_000 : unit === "years" ? 10_000 : 3_652_058;
    if (!Number.isInteger(amount) || Math.abs(amount) > limit) {
        throw new ArgumentOutOfRangeException(unit === "months" ? "months" : "value");
    }
    try {
        const result = value.add({ [unit]: amount });
        assertDateRange(result);
        return result;
    }
    catch (error) {
        if (error instanceof RangeError) {
            throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
        }
        throw error;
    }
}
/** DateTime.AddUnits truncates the integral and fractional parts separately, in 100 ns ticks. */
export function addDateTimeUnits(value, amount, ticksPerUnit) {
    if (Number.isNaN(amount)) {
        return value;
    }
    const maxUnits = Number(MAX_DATE_TIME_TICKS / BigInt(ticksPerUnit));
    if (!Number.isFinite(amount) || Math.abs(amount) > maxUnits) {
        throw new ArgumentOutOfRangeException("value");
    }
    const integral = Math.trunc(amount);
    const ticks = BigInt(integral) * BigInt(ticksPerUnit) +
        BigInt(Math.trunc((amount - integral) * ticksPerUnit));
    return addDateTimeTicks(value, ticks);
}
/** Exact tick arithmetic without constructing an intermediate Temporal.Duration. */
export function addDateTimeTicks(value, ticks) {
    try {
        const result = value.add({
            // Hours are elapsed time even on a named zone across DST. Splitting before
            // conversion keeps every tick exact beyond Number's integer precision.
            hours: Number(ticks / TICKS_PER_HOUR),
            nanoseconds: Number(ticks % TICKS_PER_HOUR) * 100,
        });
        assertDateRange(result);
        return result;
    }
    catch (error) {
        if (error instanceof RangeError) {
            throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
        }
        throw error;
    }
}
/** TimeOnly.Add(TimeSpan): discard whole days before wrapping the clock. */
export function addTimeOnly(value, span) {
    return value.add({ nanoseconds: Number(durationTicks(span) % TICKS_PER_DAY) * 100 });
}
/** TimeOnly's double overloads multiply then truncate (unlike DateTime.AddUnits). */
export function addTimeOnlyUnits(value, amount, ticksPerUnit) {
    const scaled = amount * ticksPerUnit;
    // .NET 10 floating-point to Int64 conversion saturates, and maps NaN to zero.
    const ticks = toSaturatedInt64(scaled);
    return value.add({ nanoseconds: Number(ticks % TICKS_PER_DAY) * 100 });
}
function toSaturatedInt64(value) {
    if (Number.isNaN(value)) {
        return 0n;
    }
    if (!Number.isFinite(value)) {
        return value > 0 ? MAX_INT64 : MIN_INT64;
    }
    const truncated = BigInt(Math.trunc(value));
    return truncated > MAX_INT64 ? MAX_INT64 : truncated < MIN_INT64 ? MIN_INT64 : truncated;
}
function assertDateRange(value) {
    if (value.year < 1 || value.year > 9999) {
        throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
    }
    if ("epochNanoseconds" in value) {
        const utcTicks = value.epochNanoseconds / 100n + UNIX_EPOCH_TICKS;
        if (utcTicks < 0n || utcTicks > MAX_DATE_TIME_TICKS) {
            throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
        }
    }
}
/** Subtract(DateTime/DateTimeOffset): the latter compares instants, not wall clocks. */
export function dateTimeDifference(left, right) {
    return "epochNanoseconds" in left && "epochNanoseconds" in right
        ? (left.epochNanoseconds - right.epochNanoseconds) / 100n
        : plainDateTimeTicks(left) -
            plainDateTimeTicks(right);
}
