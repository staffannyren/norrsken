/**
 * Descriptor-based LINQ runtime (#20).
 *
 * Each operator is a standalone factory the bundler drops when unused.
 * Every factory returns a tagged descriptor (`kind` + lambdas + `apply`)
 * so runtime walks via `apply` while an IQueryable provider can
 * introspect the chain by reading `kind` and the captured lambdas.
 *
 * Usage:
 *
 * ```ts
 * import { linq, where, select, toArray } from "metano-runtime/system/linq";
 *
 * const result = linq(
 *   items,
 *   where(x => x.active),
 *   select(x => x.name),
 *   toArray(),
 * );
 * ```
 */
export { LINQ_STAGES, getStages, linq, stages } from "./linq.js";
export { ExprTreeVisitor, compareValues, compileLambdaBody, evaluateExprTree, readParamName, } from "./expr-tree-visitor.js";
export { where, select, selectMany, take, skip, takeWhile, skipWhile, distinct, distinctBy, concat, union, intersect, except, append, prepend, reverse, orderBy, orderByDescending, thenBy, thenByDescending, groupBy, join, zip, defaultIfEmpty, } from "./operators.js";
export { toArray, toMap, toSet, toList, toDictionary, toHashSet, toLookup, sequenceEqual, first, firstOrDefault, last, lastOrDefault, single, singleOrDefault, any, all, count, sum, min, minNullable, max, maxNullable, minBy, minByNullable, maxBy, maxByNullable, average, averageNullable, contains, aggregate, elementAt, elementAtOrDefault, } from "./terminals.js";
export { averageInt64, averageNullableInt64, maxInt64Of, maxNullableInt64Of, maxUInt64Of, minInt64Of, minNullableInt64Of, minUInt64Of, sumInt64, } from "./int64-terminals.js";
export { Lookup } from "./lookup.js";
export { averageDecimal, averageNullableDecimal, sumDecimal } from "./decimal-terminals.js";
