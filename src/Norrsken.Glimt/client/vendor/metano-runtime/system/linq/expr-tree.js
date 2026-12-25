/**
 * Expression tree shape — IR for a lambda body, populated by the
 * compiler when the call site uses an opt-in {@link queryable} surface
 * (see `[Queryable]` attribute on the C# side, or a `Expression<Func<…>>`
 * parameter type lifted from the BCL).
 *
 * Two consumers read the same tree:
 *
 * - **IQueryable provider** (SQL / GraphQL / OData) walks the tree by
 *   `kind` to translate `(u) => u.age > 18` into `WHERE age > 18` —
 *   without parsing closure source.
 * - **Runtime** ignores the tree and calls the paired closure directly
 *   (LINQ-to-Objects fallback).
 *
 * MVP subset: enough for the common LINQ predicate / projector shapes
 * (comparison, member access, method calls, ternary, basic arithmetic).
 * Extend with new variants as concrete cases land.
 */
