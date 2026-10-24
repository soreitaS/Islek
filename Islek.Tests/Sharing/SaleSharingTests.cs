using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Sharing;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Islek.Tests.Sharing;

public sealed class SaleSharingTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    private async Task<Sale> SaleAsync(IslekDbContext db, Guid tenant, Guid user)
    {
        var product = new Product(Guid.NewGuid(), tenant, "SHARE-" + Guid.NewGuid().ToString("N"), "<img src=x onerror=alert(1)>", kind: ProductKind.Service);
        var party = new Party(Guid.NewGuid(), tenant, "C-" + Guid.NewGuid().ToString("N"), "Müşteri", true, false);
        db.Products.Add(product); db.Parties.Add(party); await db.SaveChangesAsync();
        return (await new SaleService(db).PostAsync(Guid.NewGuid(), user, new(party.Id, new(2026, 10, 20), "PRIVATE-NOTE", [new(product.Id, 2, 120, 20, PriceMode.TaxInclusive)]))).Sale;
    }
    private DbContextOptions<IslekDbContext> Options(int pool = 1) => new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = pool }.ConnectionString).Options;

    [PostgresFact]
    public async Task Fixed_snapshot_safe_retry_expiry_revocation_and_tenant_rls_protect_public_access()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var sale = await SaleAsync(db, seed.TenantId, seed.UserId); var clock = new Clock(); var tokens = new SaleShareTokens(new EphemeralDataProtectionProvider());
        var service = new SaleShareService(db, tokens, clock); var reader = new PublicSaleShareReader(Options(), tokens, clock); var key = Guid.NewGuid();
        var first = await service.CreateAsync(sale.Id, key, seed.UserId, 1); var token = tokens.Restore(first.Link.TokenCiphertext);
        Assert.False(first.Replayed); Assert.NotEqual(token, first.Link.TokenCiphertext); Assert.DoesNotContain(token, first.Link.SnapshotJson); Assert.DoesNotContain("PRIVATE-NOTE", first.Link.SnapshotJson); Assert.DoesNotContain("unitCost", first.Link.SnapshotJson);
        Assert.Equal(240, (await reader.ReadAsync(token))!.Summary.RemainingAmount);
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(100, PaymentMethod.Cash, new(2026, 10, 20), AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)));
        Assert.Equal(140, (await new CustomerSaleSummaryQuery(db).ReadAsync(sale.Id))!.RemainingAmount); Assert.Equal(240, (await reader.ReadAsync(token))!.Summary.RemainingAmount);
        var replay = await service.CreateAsync(sale.Id, key, seed.UserId, 1); Assert.True(replay.Replayed); Assert.Equal(token, tokens.Restore(replay.Link.TokenCiphertext));
        await Assert.ThrowsAsync<SaleShareConflictException>(() => service.CreateAsync(sale.Id, key, seed.UserId, 7));
        Assert.Null(await reader.ReadAsync(token[..^4] + "xxxx")); Assert.Null(await reader.ReadAsync(new string('x', 300)));
        clock.Now = first.Link.ExpiresAtUtc; Assert.Null(await reader.ReadAsync(token)); clock.Now = first.Link.ExpiresAtUtc.AddMinutes(-1);
        var current = await service.CreateAsync(sale.Id, Guid.NewGuid(), seed.UserId, 7); Assert.Equal(140, (await reader.ReadAsync(tokens.Restore(current.Link.TokenCiphertext)))!.Summary.RemainingAmount);
        Assert.True(await service.RevokeAsync(sale.Id, first.Link.Id)); Assert.True(await service.RevokeAsync(sale.Id, first.Link.Id)); Assert.Null(await reader.ReadAsync(token));
        var other = await database.SeedTenantAsync(); await using var foreign = database.Context(other.TenantId); Assert.Empty(await foreign.SaleShareLinks.IgnoreQueryFilters().ToListAsync());
        await Assert.ThrowsAsync<ShareSaleNotFoundException>(() => new SaleShareService(foreign, tokens, clock).CreateAsync(sale.Id, Guid.NewGuid(), other.UserId, 1));
        await using var unresolved = database.Context(null); Assert.Empty(await unresolved.SaleShareLinks.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(100, await db.SalePayments.SumAsync(x => x.Amount)); Assert.Equal(0, await db.StockMovements.CountAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE islek.sale_share_links SET snapshot_json = jsonb_build_object()")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        db.ChangeTracker.Clear(); var tracked = await db.SaleShareLinks.FirstAsync(); db.Entry(tracked).Property(x => x.TokenHash).CurrentValue = new string('A', 64); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Concurrent_identical_create_returns_one_link_and_one_token()
    {
        var seed = await database.SeedTenantAsync(); Sale sale; await using (var db = database.Context(seed.TenantId)) sale = await SaleAsync(db, seed.TenantId, seed.UserId);
        var tokens = new SaleShareTokens(new EphemeralDataProtectionProvider()); var clock = new Clock(); var key = Guid.NewGuid();
        async Task<(Islek.Domain.Sales.SaleShareLink Link, bool Replayed)> Create() { await using var db = new IslekDbContext(Options(10), new TestTenantContext(seed.TenantId)); return await new SaleShareService(db, tokens, clock).CreateAsync(sale.Id, key, seed.UserId, 7); }
        var results = await Task.WhenAll(Create(), Create()); Assert.Single(results, x => x.Replayed); Assert.Single(results, x => !x.Replayed); Assert.Equal(results[0].Link.TokenCiphertext, results[1].Link.TokenCiphertext);
    }

    [PostgresFact]
    public async Task Share_api_requires_owner_csrf_and_idempotency_public_snapshot_opens_without_login_then_revokes()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        var user = await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        Sale sale; await using (var db = database.Context(tenant)) sale = await SaleAsync(db, tenant, user);
        var path = $"/api/v1/tenants/{tenant}/sales/{sale.Id}/shares"; var key = Guid.NewGuid();
        using var unauthorized = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(unauthorized, HttpStatusCode.Unauthorized);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, new { days = 7 }, key); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(path, new { days = 7 }); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        foreach (var days in new[] { 0, 2, 31 }) { using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }, key); await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.Equal(await created.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(); Assert.False(body.GetProperty("publicBaseConfigured").GetBoolean()); var link = body.GetProperty("link"); Assert.Equal(JsonValueKind.Null, link.GetProperty("url").ValueKind); var publicPath = link.GetProperty("path").GetString()!;
        using var opened = await anonymous.GetAsync(publicPath); await ApiHarness.StatusAsync(opened, HttpStatusCode.OK); Assert.True(opened.Headers.CacheControl!.NoStore); Assert.Equal("no-referrer", Assert.Single(opened.Headers.GetValues("Referrer-Policy")));
        var html = await opened.Content.ReadAsStringAsync(); Assert.Contains("&lt;img", html); Assert.DoesNotContain("<img", html); Assert.DoesNotContain("PRIVATE-NOTE", html); Assert.DoesNotContain("data-export-base", html); Assert.DoesNotContain("Uygulamaya dön", html);
        using var list = await owner.GetAsync(path); await ApiHarness.StatusAsync(list, HttpStatusCode.OK); Assert.True(list.Headers.CacheControl!.NoStore); Assert.Equal(1, (await list.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("totalCount").GetInt32());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"/api/v1/tenants/{other}/sales/{sale.Id}/shares/{key}"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var revoked = await ApiHarness.SendAsync(owner, HttpMethod.Delete, path + "/" + key); await ApiHarness.StatusAsync(revoked, HttpStatusCode.NoContent);
        using var after = await anonymous.GetAsync(publicPath); await ApiHarness.StatusAsync(after, HttpStatusCode.NotFound); Assert.DoesNotContain("Müşteri", await after.Content.ReadAsStringAsync());
        using var malformed = await anonymous.GetAsync("/s/invalid-token"); await ApiHarness.StatusAsync(malformed, HttpStatusCode.NotFound);
    }

    [PostgresFact]
    public async Task Pdf_and_png_endpoints_produce_real_files_and_keep_access_private()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var anonymous = app.Client();
        var user = await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner); Sale sale;
        await using (var db = database.Context(tenant)) sale = await SaleAsync(db, tenant, user);
        var path = $"/api/v1/tenants/{tenant}/sales/{sale.Id}/summary/file/";
        foreach (var format in new[] { "png", "pdf" }) {
            using var denied = await anonymous.GetAsync(path + format); await ApiHarness.StatusAsync(denied, HttpStatusCode.Unauthorized);
            using var result = await owner.GetAsync(path + format); await ApiHarness.StatusAsync(result, HttpStatusCode.OK); Assert.True(result.Headers.CacheControl!.NoStore);
            Assert.Equal(format == "png" ? "image/png" : "application/pdf", result.Content.Headers.ContentType!.MediaType);
            var bytes = await result.Content.ReadAsByteArrayAsync(); Assert.True(bytes.Length > 1000); Assert.Equal(format == "png" ? new byte[] { 137, 80, 78, 71 } : "%PDF"u8.ToArray(), bytes[..4]);
            Assert.Contains(sale.Number, result.Content.Headers.ContentDisposition!.FileNameStar!);
        }
        using var invalid = await owner.GetAsync(path + "jpg"); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
    }
}

public sealed class ShareUrlConfigurationTests
{
    [Fact]
    public void Only_explicit_https_public_origins_enable_customer_links()
    {
        var tokens = new SaleShareTokens(new EphemeralDataProtectionProvider());
        foreach (var address in new[] { "", "http://sales.example.test", "https://localhost", "https://127.0.0.1", "https://user:pass@sales.example.test", "https://sales.example.test?x=1", "https://sales.example.test#x" }) {
            var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Sharing:PublicBaseUrl"] = address }).Build();
            Assert.False(new Islek.Api.Sharing.SaleShareUrls(config, tokens, TimeProvider.System).PublicBaseConfigured);
        }
        var valid = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Sharing:PublicBaseUrl"] = "https://sales.example.test" }).Build();
        Assert.True(new Islek.Api.Sharing.SaleShareUrls(valid, tokens, TimeProvider.System).PublicBaseConfigured);
    }
}
