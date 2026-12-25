/** System.Text.Json's default read behavior: no option set. */
const DEFAULT_READ_OPTIONS = /* @__PURE__ */ Object.freeze({});
/** System.Text.Json's default text formatting: compact text. */
const DEFAULT_WRITE_OPTIONS = /* @__PURE__ */ Object.freeze({});
function hasNoOptions(options) {
    return Object.keys(options).length === 0;
}
/**
 * Base class for generated serializer contexts. Each context holds options
 * (including custom converters) and a registry of type specs for lookup.
 *
 * Generated subclasses expose lazy getters per type (e.g., `get order()`).
 */
export class SerializerContext {
    options;
    _registry = new Map();
    constructor(options) {
        this.options = options ?? {};
    }
    /** The custom converters from the context options, if any. */
    get converters() {
        return this.options.converters;
    }
    /**
     * The read behavior of every spec this context creates, mirrored from the
     * C# context's `[JsonSourceGenerationOptions]` (FR-002, FR-048). Generated
     * contexts override it only when an option differs from System.Text.Json's
     * default.
     */
    get readOptions() {
        return DEFAULT_READ_OPTIONS;
    }
    /**
     * The text formatting of every spec this context creates, mirrored from the
     * C# context's `[JsonSourceGenerationOptions]` (`WriteIndented` and friends,
     * #752). Generated contexts override it only for an indented context.
     */
    get writeOptions() {
        return DEFAULT_WRITE_OPTIONS;
    }
    /**
     * Registers a spec in the internal registry and returns it, with the
     * context's read and write options attached. Intended to be called from lazy getters
     * in generated subclasses:
     *
     * ```ts
     * get order(): TypeSpec<Order> {
     *     return this._order ??= this.createSpec({ type: Order, ... });
     * }
     * ```
     */
    createSpec(spec) {
        const attached = this.withContextOptions(spec);
        // Only register class-backed types (those with a constructor reference).
        // [PlainObject] specs have no `type` field — they're accessed via their
        // getter on the context, not via constructor-keyed resolve().
        if (attached.type) {
            this._registry.set(attached.type, attached);
        }
        return attached;
    }
    /**
     * Returns the spec of a non-object root (a collection, dictionary, set,
     * primitive, enum, branded or nullable type). Intended to be called from
     * lazy getters in generated subclasses:
     *
     * ```ts
     * get listEpisode(): ValueSpec<Episode[] | null> {
     *     return this._listEpisode ??= this.createValueSpec({ descriptor: { kind: "array", ... } });
     * }
     * ```
     *
     * Nothing is registered: a value spec has no constructor to resolve. The
     * context's read and write options are attached, as by `createSpec`.
     */
    createValueSpec(spec) {
        return this.withContextOptions(spec);
    }
    /**
     * `spec` with the context's read and write options, under any the spec
     * declares itself. A spec stays as given when neither has one, so default
     * contexts keep their specs unchanged.
     */
    withContextOptions(spec) {
        const readOptions = { ...this.readOptions, ...spec.readOptions };
        const writeOptions = { ...this.writeOptions, ...spec.writeOptions };
        const withReads = hasNoOptions(readOptions) ? spec : { ...spec, readOptions };
        return hasNoOptions(writeOptions) ? withReads : { ...withReads, writeOptions };
    }
    /**
     * Looks up a spec by constructor reference. Returns undefined if the type
     * was not registered via createSpec().
     */
    resolve(type) {
        return this._registry.get(type);
    }
}
