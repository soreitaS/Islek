using Islek.Api.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Xunit;

namespace Islek.Tests.Configuration;

public sealed class LocalDevelopmentConfigurationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "islek-config-" + Guid.NewGuid().ToString("N"));
    public LocalDevelopmentConfigurationTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, ".local"));
        Directory.CreateDirectory(Path.Combine(_root, "İşlek.Api", "bin", "Debug", "net10.0"));
        File.WriteAllText(Path.Combine(_root, "İşlek.slnx"), "<Solution />");
        File.WriteAllText(Path.Combine(_root, ".local", "database.json"), """
            { "port": 55433, "app_password": "app;secret=example", "admin_password": "must-never-use" }
            """);
    }
    [Theory]
    [InlineData("İşlek.Api")]
    [InlineData("İşlek.Api/bin/Debug/net10.0")]
    public void Direct_development_launch_loads_only_runtime_role_and_shared_keys(string relativePath)
    {
        var config = new ConfigurationManager();
        config.AddLocalDatabaseFallback(Environment(Environments.Development, Path.Combine(_root, relativePath)));
        var connection = new NpgsqlConnectionStringBuilder(config.GetConnectionString("Islek"));
        Assert.Equal("islek_app", connection.Username); Assert.Equal(55433, connection.Port);
        Assert.Equal("app;secret=example", connection.Password);
        Assert.Null(config["admin_password"]);
        Assert.Equal(Path.Combine(_root, ".local", "data-protection"), config["DataProtection:KeyPath"]);
    }
    [Fact]
    public void Explicit_database_and_key_settings_take_priority()
    {
        var config = new ConfigurationManager();
        config.AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Islek"] = "Host=explicit;Database=test", ["DataProtection:KeyPath"] = "explicit-keys" });
        config.AddLocalDatabaseFallback(Environment(Environments.Development, _root));
        Assert.Equal("Host=explicit;Database=test", config.GetConnectionString("Islek")); Assert.Equal("explicit-keys", config["DataProtection:KeyPath"]);
    }
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Non_development_never_uses_local_credentials(string name)
    {
        var config = new ConfigurationManager(); config.AddLocalDatabaseFallback(Environment(name, _root));
        Assert.Null(config.GetConnectionString("Islek")); Assert.Null(config["DataProtection:KeyPath"]);
    }
    private static IHostEnvironment Environment(string name, string path) => new HostEnvironmentStub { EnvironmentName = name, ContentRootPath = path };
    public void Dispose() => Directory.Delete(_root, recursive: true);
    private sealed class HostEnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "Islek.Tests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
