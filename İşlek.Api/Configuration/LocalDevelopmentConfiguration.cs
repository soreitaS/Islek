using System.Text.Json;
using Npgsql;

namespace Islek.Api.Configuration;

public static class LocalDevelopmentConfiguration
{
    public static void AddLocalDatabaseFallback(this ConfigurationManager configuration, IHostEnvironment environment)
    {
        if (!environment.IsDevelopment() || !string.IsNullOrWhiteSpace(configuration.GetConnectionString("Islek"))) return;

        // Rider may use the project directory or bin directory as its working directory.
        var directory = new DirectoryInfo(environment.ContentRootPath);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "İşlek.slnx")))
            directory = directory.Parent;
        if (directory is null) return;
        var local = Path.Combine(directory.FullName, ".local");
        var settings = Path.Combine(local, "database.json");
        if (!File.Exists(settings)) return;

        using var document = JsonDocument.Parse(File.ReadAllText(settings));
        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1", Port = document.RootElement.GetProperty("port").GetInt32(), Database = "islek",
            Username = "islek_app", Password = document.RootElement.GetProperty("app_password").GetString(),
            Timeout = 5, CommandTimeout = 15
        };
        var values = new Dictionary<string, string?> { ["ConnectionStrings:Islek"] = connection.ConnectionString };
        if (string.IsNullOrWhiteSpace(configuration["DataProtection:KeyPath"]))
            values["DataProtection:KeyPath"] = Path.Combine(local, "data-protection");
        configuration.AddInMemoryCollection(values);
    }
}
