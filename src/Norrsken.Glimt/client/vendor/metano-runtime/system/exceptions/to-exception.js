import { Exception } from "./exception.js";
import { NullReferenceException } from "./null-reference-exception.js";
import { TaskCanceledException } from "./task-canceled-exception.js";
/**
 * The `name` of the `DOMException` a cancelled `fetch` (or any aborted signal)
 * rejects with.
 */
const ABORT_ERROR_NAME = "AbortError";
/** The `name` of the error a `using` declaration throws when its disposal hides another error. */
const SUPPRESSED_ERROR_NAME = "SuppressedError";
/** How many nested `SuppressedError`s `toException` unwraps at most. */
const MAX_SUPPRESSION_DEPTH = 64;
/**
 * Normalizes whatever a JavaScript `catch` caught to a `System.Exception`, as
 * the typed clauses of a C# `try` see it:
 * - an {@link Exception} passes through;
 * - a `TypeError` (what a member access on `null` throws) becomes a
 *   {@link NullReferenceException};
 * - an `AbortError` becomes a {@link TaskCanceledException};
 * - any other `Error` (a `RangeError`, a `SyntaxError`, …) is wrapped in an
 *   {@link Exception};
 * - any other thrown value becomes an {@link Exception} carrying its text.
 *
 * A wrapper keeps the original's `message` and `stack`, and holds the original
 * as its `innerException` (`cause`). A `TypeError` thrown on purpose by
 * third-party JavaScript is also reported as a `NullReferenceException`.
 *
 * A `SuppressedError` (what a `using` declaration throws when its body and its
 * disposal both fail) is unwrapped to its `error`, the disposal's exception,
 * which is the one a C# `finally` lets through (spec FR-111).
 */
export function toException(thrown) {
    const value = withoutSuppression(thrown);
    if (value instanceof Exception) {
        return value;
    }
    if (!(value instanceof Error)) {
        return new Exception(String(value));
    }
    const wrapper = wrap(value);
    if (value.stack !== undefined) {
        wrapper.stack = value.stack;
    }
    return wrapper;
}
/**
 * The exception a chain of `SuppressedError`s ends with, following `error`. A chain longer
 * than {@link MAX_SUPPRESSION_DEPTH} (a cyclic `error`) stops at the error it reached.
 */
function withoutSuppression(value, depth = 0) {
    return isSuppressedError(value) && depth < MAX_SUPPRESSION_DEPTH
        ? withoutSuppression(value.error, depth + 1)
        : value;
}
/**
 * Whether `value` is a `SuppressedError`: the native class, or the stand-in TypeScript's
 * downlevel `using` helpers build on an engine without one, which only carries the name.
 */
function isSuppressedError(value) {
    return (value instanceof Error &&
        !(value instanceof Exception) &&
        value.name === SUPPRESSED_ERROR_NAME &&
        "error" in value);
}
function wrap(error) {
    if (error instanceof TypeError) {
        return new NullReferenceException(error.message, error);
    }
    if (error.name === ABORT_ERROR_NAME) {
        return new TaskCanceledException(error.message, error);
    }
    return new Exception(error.message, error);
}
export function tryFilter(filter, value) {
    try {
        return filter(value);
    }
    catch {
        return false;
    }
}
