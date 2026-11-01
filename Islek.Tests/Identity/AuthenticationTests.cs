using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Identity;

public sealed class AuthenticationTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task UI_shell_and_assets_are_public_while_business_data_requires_authentication()
    {
        using var api = new ApiHarness(database);
        using var client = api.Client();
        using var page = await client.GetAsync("/");
        await ApiHarness.StatusAsync(page, HttpStatusCode.OK);
        Assert.Equal("text/html", page.Content.Headers.ContentType?.MediaType);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("İşlek", html);
        Assert.Contains("blazor.webassembly.js", html);
        Assert.DoesNotContain("/assets/app.js", html);
        Assert.Contains("script-src 'self'", page.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", page.Headers.GetValues("X-Content-Type-Options").Single());
        foreach (var asset in new[] { "/assets/app.css", "/assets/favicon.svg", "/js/ui.js", "/assets/sale-summary.css", "/assets/sale-summary.js", "/assets/whatsapp.js" })
            await ApiHarness.StatusAsync(await client.GetAsync(asset), HttpStatusCode.OK);
        foreach (var removed in new[] { "app.js", "api.js", "views.js", "icons.js", "sale-totals.js" })
        {
            using var response = await client.GetAsync("/assets/" + removed);
            Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized);
        }
        using var oldLink = await client.GetAsync("/ui/sales?id=123");
        Assert.Equal(HttpStatusCode.TemporaryRedirect, oldLink.StatusCode);
        Assert.Equal("/sales?id=123", oldLink.Headers.Location?.OriginalString);
        using var missingApi = await client.GetAsync("/api/v1/not-a-route");
        Assert.Equal(HttpStatusCode.NotFound, missingApi.StatusCode);
        Assert.DoesNotContain("blazor.webassembly", await missingApi.Content.ReadAsStringAsync());
        await ApiHarness.StatusAsync(await client.GetAsync("/api/v1/tenants"), HttpStatusCode.Unauthorized);
        await ApiHarness.StatusAsync(await client.GetAsync($"/api/v1/tenants/{Guid.NewGuid()}/products"), HttpStatusCode.Unauthorized);
    }

    [PostgresFact]
    public async Task Production_auth_cookie_is_secure_and_requires_https()
    {
        using var api = new ApiHarness(database, "Production");
        using var client = api.Client();
        var email = "secure-" + Guid.NewGuid().ToString("N") + "@example.test";
        await ApiHarness.RegisterAsync(client, email, login: false);
        using var login = await ApiHarness.SendAsync(client, HttpMethod.Post, "/api/v1/auth/login", new { email, password = ApiHarness.Password });
        await ApiHarness.StatusAsync(login, HttpStatusCode.NoContent);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), x => x.StartsWith("Islek.Auth=", StringComparison.Ordinal));
        Assert.Contains("; secure", cookie.ToLowerInvariant());
        await ApiHarness.StatusAsync(await client.GetAsync("/api/v1/auth/me"), HttpStatusCode.OK);
    }

    [PostgresFact]
    public async Task Profile_failure_rolls_back_identity_registration_too()
    {
        await using var admin = database.Context(null, admin: true);
        // Yalnızca bu testin geçici veritabanında, ikinci INSERT'e kontrollü hata verilir.
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.reject_test_profile() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.display_name = 'RollbackProbe' THEN
                    RAISE EXCEPTION 'controlled profile failure';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER reject_test_profile BEFORE INSERT ON islek.users
                FOR EACH ROW EXECUTE FUNCTION islek.reject_test_profile();
            """);
        try
        {
            using var api = new ApiHarness(database);
            using var client = api.Client();
            var email = "rollback-" + Guid.NewGuid().ToString("N") + "@example.test";
            await ApiHarness.StatusAsync(await ApiHarness.SendAsync(client, HttpMethod.Post, "/api/v1/auth/register",
                new { email, password = ApiHarness.Password, displayName = "RollbackProbe" }), HttpStatusCode.InternalServerError);
            await using var auth = database.IdentityContext(admin: true);
            Assert.False(await auth.Users.AnyAsync(x => x.NormalizedEmail == email.ToUpperInvariant()));
            Assert.False(await admin.Users.IgnoreQueryFilters().AnyAsync(x => x.DisplayName == "RollbackProbe"));
        }
        finally
        {
            await admin.Database.ExecuteSqlRawAsync("""
                DROP TRIGGER reject_test_profile ON islek.users;
                DROP FUNCTION islek.reject_test_profile();
                """);
        }
    }

    [PostgresFact]
    public async Task Anonymous_business_access_is_401_and_public_health_remains_available()
    {
        using var api = new ApiHarness(database);
        using var client = api.Client();
        var tenant = Guid.NewGuid();
        foreach (var path in new[] { "/api/v1/auth/me", "/api/v1/tenants", $"/api/v1/tenants/{tenant}/products",
                     $"/api/v1/tenants/{tenant}/parties", $"/api/v1/tenants/{tenant}/memberships" })
            await ApiHarness.StatusAsync(await client.GetAsync(path), HttpStatusCode.Unauthorized);
        await ApiHarness.StatusAsync(await client.PostAsJsonAsync($"/api/v1/tenants/{tenant}/products", ApiHarness.Product()), HttpStatusCode.Unauthorized);
        await ApiHarness.StatusAsync(await client.GetAsync("/health/live"), HttpStatusCode.OK);
        await ApiHarness.StatusAsync(await client.GetAsync("/health/ready"), HttpStatusCode.OK);
    }

    [PostgresFact]
    public async Task Registration_login_and_tenant_onboarding_use_restricted_database_role()
    {
        using var api = new ApiHarness(database);
        using var client = api.Client();
        var userId = await ApiHarness.RegisterAsync(client);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/auth/me");
        Assert.Equal(userId, me.GetProperty("userId").GetGuid());
        Assert.Empty(await client.GetFromJsonAsync<JsonElement[]>("/api/v1/tenants") ?? []);
        var tenant = await ApiHarness.CreateTenantAsync(client);
        var list = await client.GetFromJsonAsync<JsonElement[]>("/api/v1/tenants");
        Assert.Equal(tenant, Assert.Single(list!).GetProperty("tenantId").GetGuid());
        await using var auth = database.IdentityContext(admin: true);
        var stored = await auth.Users.SingleAsync(x => x.Id == userId);
        Assert.NotNull(stored.PasswordHash);
        Assert.NotEqual(ApiHarness.Password, stored.PasswordHash);
        await using var db = database.Context(tenant, admin: true);
        Assert.Equal(userId, (await db.Users.SingleAsync()).Id);
        Assert.Equal(userId, (await db.Memberships.SingleAsync()).UserId);
    }

    [PostgresFact]
    public async Task Unsafe_requests_require_CSRF_even_for_login_and_register()
    {
        using var api = new ApiHarness(database);
        using var client = api.Client();
        var email = "csrf-" + Guid.NewGuid().ToString("N") + "@example.test";
        await ApiHarness.StatusAsync(await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = ApiHarness.Password, displayName = "Pilot" }), HttpStatusCode.BadRequest);
        await ApiHarness.RegisterAsync(client, email);
        await ApiHarness.StatusAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = ApiHarness.Password }), HttpStatusCode.BadRequest);
        await ApiHarness.StatusAsync(await client.PostAsJsonAsync("/api/v1/tenants", new { name = "CSRF" }), HttpStatusCode.BadRequest);
        await ApiHarness.StatusAsync(await client.PostAsync("/api/v1/auth/logout", null), HttpStatusCode.BadRequest);
        var tenant = await ApiHarness.CreateTenantAsync(client);
        await ApiHarness.StatusAsync(await client.PostAsJsonAsync($"/api/v1/tenants/{tenant}/products", ApiHarness.Product()), HttpStatusCode.BadRequest);
    }

    [PostgresFact]
    public async Task Logout_invalidates_other_sessions_and_cookie_is_HttpOnly()
    {
        using var api = new ApiHarness(database);
        using var first = api.Client();
        using var second = api.Client();
        var email = "logout-" + Guid.NewGuid().ToString("N") + "@example.test";
        await ApiHarness.RegisterAsync(first, email);
        using var login = await ApiHarness.SendAsync(second, HttpMethod.Post, "/api/v1/auth/login", new { email, password = ApiHarness.Password });
        await ApiHarness.StatusAsync(login, HttpStatusCode.NoContent);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"), x => x.StartsWith("Islek.Auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        Assert.Contains("samesite=lax", cookie.ToLowerInvariant());
        await ApiHarness.StatusAsync(await first.GetAsync("/api/v1/auth/me"), HttpStatusCode.OK);
        await ApiHarness.StatusAsync(await second.GetAsync("/api/v1/auth/me"), HttpStatusCode.OK);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(first, HttpMethod.Post, "/api/v1/auth/logout"), HttpStatusCode.NoContent);
        await ApiHarness.StatusAsync(await first.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized);
        await ApiHarness.StatusAsync(await second.GetAsync("/api/v1/auth/me"), HttpStatusCode.Unauthorized);
    }

    [PostgresFact]
    public async Task Failed_password_attempts_lock_account_and_correct_password_does_not_bypass_lockout()
    {
        using var api = new ApiHarness(database);
        using var client = api.Client();
        var email = "lockout-" + Guid.NewGuid().ToString("N") + "@example.test";
        var userId = await ApiHarness.RegisterAsync(client, email, login: false);
        for (var i = 0; i < 5; i++)
            await ApiHarness.StatusAsync(await ApiHarness.SendAsync(client, HttpMethod.Post, "/api/v1/auth/login",
                new { email, password = "IncorrectPassword123" }), HttpStatusCode.Unauthorized);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(client, HttpMethod.Post, "/api/v1/auth/login",
            new { email, password = ApiHarness.Password }), HttpStatusCode.Unauthorized);
        await using var db = database.IdentityContext(admin: true);
        Assert.True((await db.Users.SingleAsync(x => x.Id == userId)).LockoutEnd > DateTimeOffset.UtcNow);
    }

    [PostgresFact]
    public async Task Duplicate_registration_is_case_insensitive_and_keeps_single_profile()
    {
        using var api = new ApiHarness(database);
        using var client = api.Client();
        var email = "duplicate-" + Guid.NewGuid().ToString("N") + "@example.test";
        var userId = await ApiHarness.RegisterAsync(client, email, login: false);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(client, HttpMethod.Post, "/api/v1/auth/register",
            new { email = email.ToUpperInvariant(), password = ApiHarness.Password, displayName = "Tekrar" }), HttpStatusCode.Conflict);
        await using var auth = database.IdentityContext(admin: true);
        Assert.Equal(1, await auth.Users.CountAsync(x => x.NormalizedEmail == email.ToUpperInvariant()));
        await using var db = database.Context(null, admin: true);
        Assert.Equal(1, await db.Users.IgnoreQueryFilters().CountAsync(x => x.Id == userId));
    }

    [PostgresFact]
    public async Task Auth_endpoints_rate_limit_repeated_requests()
    {
        using var api = new ApiHarness(database);
        using var client = api.Client();
        for (var i = 0; i < 11; i++)
        {
            using var response = await ApiHarness.SendAsync(client, HttpMethod.Post, "/api/v1/auth/login",
                new { email = "unknown@example.test", password = "IncorrectPassword123" });
            await ApiHarness.StatusAsync(response, i < 10 ? HttpStatusCode.Unauthorized : HttpStatusCode.TooManyRequests);
        }
    }
}
