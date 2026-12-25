/**
 * Whether `value` is a {@link Boxed}, by the `$boxed` marker it carries (it also needs an object `type`, so a JSON object carrying `$boxed: true` is not taken for one; a type-only dependency
 * on the class, so a program that never boxes does not bundle it). A marker rather than
 * `instanceof` also lets two copies of the runtime recognize each other's boxes.
 */
export function isBoxed(value) {
    const candidate = value;
    return (candidate?.$boxed === true && typeof candidate.type === "object" && candidate.type !== null);
}
