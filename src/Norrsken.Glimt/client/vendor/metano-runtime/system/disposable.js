import { implementsInterface } from "./reflection/implements-interface.js";
/**
 * Runs `dispose` on `resource`: the body of the `[Symbol.dispose]()` alias every generated
 * `IDisposable` implementer declares (spec FR-111), which passes the method that implements
 * `Dispose()` under its emitted name (`disposeResource(this, this.dispose)`).
 *
 * The binding is the polyfill anchor. Building it installs `Symbol.dispose` first when the
 * engine has none (stable Safari), as `Symbol.for("Symbol.dispose")`, the key TypeScript's
 * downlevel `using` helpers then read. The ordering rests on the ESM graph: a generated
 * module imports this one, and this module never imports generated code, so even in an
 * import cycle between generated modules it is evaluated before any class whose
 * `[Symbol.dispose]` key it defines; a bundle that keeps an implementer keeps this
 * initializer (the alias reads it), and one that keeps none keeps nothing (spec 011 FR-043).
 */
export const disposeResource = 
// Pure for bundlers: kept, and run at load, only while a generated alias reads it.
/* @__PURE__ */ createResourceDisposer();
function createResourceDisposer() {
    installSymbolDispose();
    return disposeThrough;
}
/** Defines `Symbol.dispose` as `Symbol.for("Symbol.dispose")` on an engine without it. */
function installSymbolDispose() {
    const symbols = Symbol;
    symbols.dispose ??= Symbol.for("Symbol.dispose");
}
function disposeThrough(resource, dispose) {
    dispose.call(resource);
}
/**
 * The descriptor of {@link IDisposable}. The test is nominal, as in .NET: a value is
 * `IDisposable` only when its class descriptor lists the interface, never because it has a
 * `dispose` method.
 */
export const IDisposable$runtimeType = {
    kind: "interface",
    name: "IDisposable",
    fullName: "System.IDisposable",
    namespace: "System",
    baseInterfaces: [],
    plainImplementers: [],
    test: (value) => implementsInterface(value, IDisposable$runtimeType),
};
