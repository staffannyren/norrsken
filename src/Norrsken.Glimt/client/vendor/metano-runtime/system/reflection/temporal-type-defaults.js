import { Temporal } from "@js-temporal/polyfill";
import { toStringTag } from "./to-string-tag.js";
const dateTimeZero = () => new Temporal.PlainDateTime(1, 1, 1);
const dateTimeOffsetZero = () => Temporal.ZonedDateTime.from("0001-01-01T00:00:00+00:00[+00:00]");
const dateOnlyZero = () => new Temporal.PlainDate(1, 1, 1);
const timeOnlyZero = () => new Temporal.PlainTime(0, 0, 0);
const timeSpanZero = () => new Temporal.Duration();
/**
 * Temporal descriptors with `default` and `create` factories, kept in their own
 * module so `castTo`, `isType`, and `getRuntimeType` do not import `@js-temporal/polyfill`.
 */
export const DateTimeDefaultType = {
    kind: "primitive",
    name: "DateTime",
    fullName: "System.DateTime",
    namespace: "System",
    primitive: "DateTime",
    test: (value) => toStringTag(value) === "[object Temporal.PlainDateTime]",
    default: dateTimeZero,
    create: dateTimeZero,
};
export const DateTimeOffsetDefaultType = {
    kind: "primitive",
    name: "DateTimeOffset",
    fullName: "System.DateTimeOffset",
    namespace: "System",
    primitive: "DateTimeOffset",
    test: (value) => toStringTag(value) === "[object Temporal.ZonedDateTime]",
    default: dateTimeOffsetZero,
    create: dateTimeOffsetZero,
};
export const DateOnlyDefaultType = {
    kind: "primitive",
    name: "DateOnly",
    fullName: "System.DateOnly",
    namespace: "System",
    primitive: "DateOnly",
    test: (value) => toStringTag(value) === "[object Temporal.PlainDate]",
    default: dateOnlyZero,
    create: dateOnlyZero,
};
export const TimeOnlyDefaultType = {
    kind: "primitive",
    name: "TimeOnly",
    fullName: "System.TimeOnly",
    namespace: "System",
    primitive: "TimeOnly",
    test: (value) => toStringTag(value) === "[object Temporal.PlainTime]",
    default: timeOnlyZero,
    create: timeOnlyZero,
};
export const TimeSpanDefaultType = {
    kind: "primitive",
    name: "TimeSpan",
    fullName: "System.TimeSpan",
    namespace: "System",
    primitive: "TimeSpan",
    test: (value) => toStringTag(value) === "[object Temporal.Duration]",
    default: timeSpanZero,
    create: timeSpanZero,
};
