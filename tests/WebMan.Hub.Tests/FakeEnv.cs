using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace WebMan.Hub.Tests;

public class FakeEnv : IWebHostEnvironment
{
    public FakeEnv(string contentRoot) => ContentRootPath = contentRoot;

    public string EnvironmentName { get; set; } = "Test";
    public string ApplicationName { get; set; } = "WebMan.Hub.Tests";
    public string WebRootPath { get; set; } = "";
    public IFileProvider WebRootFileProvider { get; set; } = null!;
    public string ContentRootPath { get; set; }
    public IFileProvider ContentRootFileProvider { get; set; } = null!;
}
