import { ArgumentException, ArgumentNullException, InvalidOperationException, TaskCanceledException, } from "./exceptions/index.js";
const ALREADY_COMPLETED_MESSAGE = "An attempt was made to transition a task to a final state when it had already completed.";
/**
 * `System.Threading.Tasks.TaskCompletionSource<T>`: a promise (`task`) settled from outside.
 * The first `set*` / `trySet*` call wins; `set*` after that throws `InvalidOperationException`
 * and `trySet*` returns `false`. A faulted or canceled task whose rejection nobody observes
 * does not become an unhandled rejection, as an unobserved .NET task does not crash.
 */
export class TaskCompletionSource {
    task;
    resolveTask;
    rejectTask;
    completed = false;
    constructor() {
        this.task = new Promise((resolve, reject) => {
            this.resolveTask = resolve;
            this.rejectTask = reject;
        });
        this.task.catch(() => undefined);
    }
    /** `TrySetResult(value)`. */
    trySetResult(value) {
        return this.complete(() => this.resolveTask(value));
    }
    /** `TrySetException(exception)`. */
    trySetException(exception) {
        return this.complete(() => this.rejectTask(exception));
    }
    /**
     * `TrySetException(IEnumerable<Exception>)`: the task faults with the first exception, which
     * is what awaiting it throws.
     *
     * @throws ArgumentNullException for `null`.
     * @throws ArgumentException for an empty sequence.
     */
    trySetExceptions(exceptions) {
        return this.trySetException(firstException(exceptions));
    }
    /** `SetException(IEnumerable<Exception>)`. */
    setExceptions(exceptions) {
        this.setException(firstException(exceptions));
    }
    /** `TrySetCanceled()`. */
    trySetCanceled() {
        return this.complete(() => this.rejectTask(new TaskCanceledException()));
    }
    /** `SetResult(value)`. */
    setResult(value) {
        this.require(this.trySetResult(value));
    }
    /** `SetException(exception)`. */
    setException(exception) {
        this.require(this.trySetException(exception));
    }
    /** `SetCanceled()`. */
    setCanceled() {
        this.require(this.trySetCanceled());
    }
    complete(settle) {
        if (this.completed) {
            return false;
        }
        this.completed = true;
        settle();
        return true;
    }
    require(succeeded) {
        if (!succeeded) {
            throw new InvalidOperationException(ALREADY_COMPLETED_MESSAGE);
        }
    }
}
function firstException(exceptions) {
    if (exceptions === null) {
        throw new ArgumentNullException("exceptions");
    }
    for (const exception of exceptions) {
        return exception;
    }
    throw new ArgumentException("The exceptions collection was empty.", "exceptions");
}
