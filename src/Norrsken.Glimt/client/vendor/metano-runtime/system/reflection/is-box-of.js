import { isBoxed } from "./is-boxed.js";
/** Whether `value` is a box of exactly `type` (by `fullName`); a raw value never is. */
export function isBoxOf(value, type) {
    return isBoxed(value) && value.type.fullName === type.fullName;
}
