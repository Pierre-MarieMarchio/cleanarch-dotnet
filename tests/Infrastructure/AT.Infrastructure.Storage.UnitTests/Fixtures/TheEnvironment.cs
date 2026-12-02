using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace AppTemplate.Infrastructure.Storage.UnitTests.Fixtures;

internal static class TheEnvironment
{
    public static IHostEnvironment Development { get; } = new NamedEnvironment(Environments.Development);

    public static IHostEnvironment Production { get; } = new NamedEnvironment(Environments.Production);

    private sealed class NamedEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "AppTemplate.Infrastructure.Storage.UnitTests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
