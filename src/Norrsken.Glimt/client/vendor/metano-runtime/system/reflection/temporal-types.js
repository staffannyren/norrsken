import { toStringTag } from "./to-string-tag.js";
// Each type is recognized by the `Symbol.toStringTag` of its Temporal class (the one the
// polyfill and the native API both expose). `default`/`create` factories live in
// `temporal-type-defaults.ts` so `castTo`/`getRuntimeType` do not import the polyfill.
export const DateTimeType = {
    kind: "primitive",
    name: "DateTime",
    fullName: "System.DateTime",
    namespace: "System",
    primitive: "DateTime",
    test: (value) => toStringTag(value) === "[object Temporal.PlainDateTime]",
};
export const DateTimeOffsetType = {
    kind: "primitive",
    name: "DateTimeOffset",
    fullName: "System.DateTimeOffset",
    namespace: "System",
    primitive: "DateTimeOffset",
    test: (value) => toStringTag(value) === "[object Temporal.ZonedDateTime]",
};
export const DateOnlyType = {
    kind: "primitive",
    name: "DateOnly",
    fullName: "System.DateOnly",
    namespace: "System",
    primitive: "DateOnly",
    test: (value) => toStringTag(value) === "[object Temporal.PlainDate]",
};
export const TimeOnlyType = {
    kind: "primitive",
    name: "TimeOnly",
    fullName: "System.TimeOnly",
    namespace: "System",
    primitive: "TimeOnly",
    test: (value) => toStringTag(value) === "[object Temporal.PlainTime]",
};
export const TimeSpanType = {
    kind: "primitive",
    name: "TimeSpan",
    fullName: "System.TimeSpan",
    namespace: "System",
    primitive: "TimeSpan",
    test: (value) => toStringTag(value) === "[object Temporal.Duration]",
};
