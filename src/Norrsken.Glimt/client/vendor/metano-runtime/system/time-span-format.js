import { durationTicks } from "./temporal-helpers.js";
/** TimeSpan's invariant constant (c) text, including all seven fractional tick digits. */
export function formatTimeSpan(value) {
    if (value == null) {
        return "";
    }
    const ticks = durationTicks(value);
    const magnitude = ticks < 0n ? -ticks : ticks;
    const days = magnitude / 864000000000n;
    const hours = ((magnitude / 36000000000n) % 24n).toString().padStart(2, "0");
    const minutes = ((magnitude / 600000000n) % 60n).toString().padStart(2, "0");
    const seconds = ((magnitude / 10000000n) % 60n).toString().padStart(2, "0");
    const fraction = magnitude % 10000000n;
    const prefix = `${ticks < 0n ? "-" : ""}${days ? `${days}.` : ""}`;
    const suffix = fraction ? `.${fraction.toString().padStart(7, "0")}` : "";
    return `${prefix}${hours}:${minutes}:${seconds}${suffix}`;
}
