using Metano.Annotations;

// Tells Metano that these types already exist in the npm package, so that a page can import them.
[assembly: TranspileAssembly, EmitPackage("@norrsken/glimt")]
