using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Islek.Tests.Identity;

internal sealed class ApiHarness : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly string _keyPath = Path.Combine(Path.GetTempPath(), "islek-test-keys-" + Guid.NewGuid().ToString("N"));
    public const string Password = "PilotPassword123!";
    private readonly string _environment;
    public TimeProvider? Clock { get; init; }

    public ApiHarness(PostgresFixture database, string environment = "Development", string? publicBaseUrl = null,
        ILoggerProvider? loggerProvider = null)
    {
        _environment = environment;
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Islek"] = database.AppConnectionString,
                ["DataProtection:KeyPath"] = _keyPath,
                ["Sharing:PublicBaseUrl"] = publicBaseUrl ?? ""
            }));
            if (Clock is { } clock)
                builder.ConfigureServices(services => services.AddSingleton(clock));
            if (loggerProvider is not null)
                builder.ConfigureLogging(logging =>
                {
                    logging.AddProvider(loggerProvider).AddFilter("Microsoft.AspNetCore", LogLevel.Trace);
                    logging.Services.Configure<LoggerFilterOptions>(options => options.Rules.Add(
                        new LoggerFilterRule(loggerProvider.GetType().FullName, "Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Trace, null)));
                });
        });
    }

    public HttpClient Client() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false, HandleCookies = true,
        BaseAddress = new Uri(_environment == "Development" ? "http://localhost" : "https://localhost")
    });

    public static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? payload = null, Guid? key = null)
    {
        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/csrf");
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("requestToken").GetString());
        if (key.HasValue) request.Headers.Add("Idempotency-Key", key.Value.ToString("D"));
        if (payload is not null)
            request.Content = JsonContent.Create(payload);
        return await client.SendAsync(request);
    }

    public static async Task<Guid> RegisterAsync(HttpClient client, string? email = null, bool login = true)
    {
        email ??= "pilot-" + Guid.NewGuid().ToString("N") + "@example.test";
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/register",
            new { email, password = Password, displayName = "Pilot kullanıcı" });
        await StatusAsync(response, HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var userId = body.GetProperty("userId").GetGuid();
        if (login)
        {
            using var signedIn = await SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", new { email, password = Password });
            await StatusAsync(signedIn, HttpStatusCode.NoContent);
        }
        return userId;
    }

    public static async Task<Guid> CreateTenantAsync(HttpClient client, string name = "Pilot işletme")
    {
        using var response = await SendAsync(client, HttpMethod.Post, "/api/v1/tenants", new { name });
        await StatusAsync(response, HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Owner", body.GetProperty("role").GetString());
        return body.GetProperty("tenantId").GetGuid();
    }

    public static async Task<Guid> AddEmployeeAsync(HttpClient owner, Guid tenant, Guid userId)
    {
        using var response = await SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{tenant}/memberships", new { userId });
        await StatusAsync(response, HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Employee", body.GetProperty("role").GetString());
        return body.GetProperty("id").GetGuid();
    }

    public static object Product(string sku = "KILIF-01", string? barcode = "8680000000001") =>
        new { sku, name = "Telefon kılıfı", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive", barcode };

    public static async Task StatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.True(response.StatusCode == expected,
            $"Beklenen {(int)expected}, alınan {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    public void Dispose()
    {
        _factory.Dispose();
        if (Directory.Exists(_keyPath))
            Directory.Delete(_keyPath, recursive: true);
    }
}
