using System.Runtime.Versioning;
using Demo;

[assembly: SupportedOSPlatform("browser")]

await BrowserDom.LoadAsync();
BrowserDom.Show(App.Root, "#app");
