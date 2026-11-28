using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ItsNearby.UnitTests;

/// <summary>Minimal host environment so tests can choose Development, Staging or Production.</summary>
internal sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = environmentName;
    public string ApplicationName { get; set; } = "ItsNearby.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
