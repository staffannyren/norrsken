import { isBoxed } from "./is-boxed.js";
/**
 * The raw value of a {@link Boxed}; anything else comes back unchanged. Shallow: a box inside
 * an array or an object is left alone.
 */
export function unbox(value) {
    return isBoxed(value) ? value.value : value;
}
