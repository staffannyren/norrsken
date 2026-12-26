using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace Norrsken.Tests;

internal sealed class TestEnvironment(string root, string name = "Test") : IWebHostEnvironment
{
    public string ContentRootPath { get; set; } = root;
    public string WebRootPath { get; set; } = root;
    public string EnvironmentName { get; set; } = name;
    public string ApplicationName { get; set; } = "Test";
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
}
