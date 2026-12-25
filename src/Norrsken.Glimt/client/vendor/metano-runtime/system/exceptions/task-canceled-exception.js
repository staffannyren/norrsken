import { OperationCanceledException } from "./operation-canceled-exception.js";
/** The message `new System.Threading.Tasks.TaskCanceledException()` carries on .NET. */
const TASK_CANCELED_EXCEPTION_MESSAGE = "A task was canceled.";
let TaskCanceledException$rt;
/** Mirrors `System.Threading.Tasks.TaskCanceledException`: a canceled task. */
export class TaskCanceledException extends OperationCanceledException {
    name = "TaskCanceledException";
    constructor(message, innerException) {
        super(message ?? TASK_CANCELED_EXCEPTION_MESSAGE, innerException);
    }
    get $typeNamespace() {
        return "System.Threading.Tasks";
    }
    /**
     * The runtime type descriptor of `System.Threading.Tasks.TaskCanceledException`: a data literal built on first read,
     * so an unused class costs nothing and a thrown one pulls in no reflection code.
     */
    static get $runtimeType() {
        return (TaskCanceledException$rt ??= {
            kind: "class",
            name: "TaskCanceledException",
            fullName: "System.Threading.Tasks.TaskCanceledException",
            namespace: "System.Threading.Tasks",
            ctor: TaskCanceledException,
            base: () => OperationCanceledException.$runtimeType,
            interfaces: [],
            typeParameters: [],
            isAbstract: false,
            isValueType: false,
            create: () => new TaskCanceledException(),
            test: (value) => value instanceof TaskCanceledException,
        });
    }
}
