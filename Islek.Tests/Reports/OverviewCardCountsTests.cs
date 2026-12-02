using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Reports;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Islek.Tests.Reports;

public sealed class OverviewCardCountsTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Counts_cover_full_catalogues_archived_products_dual_roles_and_general_customer_without_loading_pages()
    {
        var seed = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId);
        for (var i = 0; i < 120; i++)
        {
            var product = new Product(Guid.NewGuid(), seed.TenantId, $"P-{i:D3}", "Ürün",
                kind: i % 2 == 0 ? ProductKind.Service : ProductKind.Stock);
            if (i % 4 == 0) product.SetActive(false);
            db.Products.Add(product);
            db.Parties.Add(new Party(Guid.NewGuid(), seed.TenantId, $"C-{i:D3}", "Cari", i % 3 != 1, i % 3 != 0));
        }
        db.Parties.Add(Party.GeneralCustomer(seed.TenantId, "GENERAL"));
        await db.SaveChangesAsync();
        var actual = await new OverviewCardCountsQuery(db).ReadAsync();
        Assert.Equal(new OverviewCardCounts(121, 122, 82, 81), actual);
        Assert.True(actual.CustomerCount + actual.SupplierCount > actual.PartyCount);
        var foreign = await database.SeedTenantAsync();
        // Alternate the same one-connection pool between tenants and an unresolved context.
        foreach (var tenant in new Guid?[] { foreign.TenantId, seed.TenantId, null, foreign.TenantId })
        {
            await using var next = database.Context(tenant);
            var expected = tenant == seed.TenantId ? actual : tenant is null
                ? new OverviewCardCounts(0, 0, 0, 0) : new OverviewCardCounts(1, 1, 1, 1);
            Assert.Equal(expected, await new OverviewCardCountsQuery(next).ReadAsync());
        }
    }

    [PostgresFact]
    public async Task Product_and_party_counts_share_one_snapshot_during_a_concurrent_card_creation()
    {
        var seed = await database.SeedTenantAsync();
        var injected = false;
        var interceptor = new BeforePartyCount(async () =>
        {
            await using var writer = database.Context(seed.TenantId, admin: true);
            writer.Parties.Add(new Party(Guid.NewGuid(), seed.TenantId, "LATE", "Yeni müşteri", true, false));
            await writer.SaveChangesAsync(); injected = true;
        });
        await using var reader = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>()
            .UseNpgsql(database.AppConnectionString).AddInterceptors(interceptor).Options, new TestTenantContext(seed.TenantId));
        Assert.Equal(new OverviewCardCounts(1, 1, 1, 1), await new OverviewCardCountsQuery(reader).ReadAsync());
        Assert.True(injected);
        Assert.Equal(new OverviewCardCounts(1, 2, 2, 1), await new OverviewCardCountsQuery(reader).ReadAsync());
    }

    private sealed class BeforePartyCount(Func<Task> write) : DbCommandInterceptor
    {
        private bool _called;
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!_called && command.CommandText.Contains("FROM islek.parties", StringComparison.Ordinal))
            { _called = true; await write(); }
            return result;
        }
    }

    [PostgresFact]
    public async Task Api_exposes_only_counts_to_active_members_and_rejects_anonymous_foreign_or_inactive_members()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client(); using var worker = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var uid = await ApiHarness.RegisterAsync(worker);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        var membership = await ApiHarness.AddEmployeeAsync(owner, tenant, uid);
        var path = $"/api/v1/tenants/{tenant}/overview/card-counts";
        foreach (var client in new[] { owner, worker })
        {
            using var success = await client.GetAsync(path); await ApiHarness.StatusAsync(success, HttpStatusCode.OK);
            Assert.True(success.Headers.CacheControl!.NoStore);
            var body = await success.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(new[] { "customerCount", "partyCount", "productCount", "supplierCount" }, body.EnumerateObject().Select(x => x.Name).Order().ToArray());
            Assert.All(body.EnumerateObject(), x => Assert.Equal(0, x.Value.GetInt32()));
        }
        await using (var db = database.Context(tenant))
        {
            var member = await db.Memberships.SingleAsync(x => x.Id == membership);
            member.ConfigureSalesAccess(MembershipRole.Cashier, true, true, true, true, true, 100);
            db.Products.Add(new Product(Guid.NewGuid(), tenant, "P", "Ürün"));
            db.Parties.Add(new Party(Guid.NewGuid(), tenant, "BOTH", "Müşteri ve tedarikçi", true, true));
            await db.SaveChangesAsync();
        }
        using (var cashier = await worker.GetAsync(path))
        {
            await ApiHarness.StatusAsync(cashier, HttpStatusCode.OK);
            Assert.Equal(new OverviewCardCounts(1, 1, 1, 1), await cashier.Content.ReadFromJsonAsync<OverviewCardCounts>());
        }
        using (var denied = await anonymous.GetAsync(path))
        { await ApiHarness.StatusAsync(denied, HttpStatusCode.Unauthorized); Assert.True(denied.Headers.CacheControl!.NoStore); }
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using (var foreign = await worker.GetAsync($"/api/v1/tenants/{other}/overview/card-counts"))
        { await ApiHarness.StatusAsync(foreign, HttpStatusCode.Forbidden); Assert.True(foreign.Headers.CacheControl!.NoStore); }
        using (var deactivated = await ApiHarness.SendAsync(owner, HttpMethod.Delete,
                   $"/api/v1/tenants/{tenant}/memberships/{membership}"))
            await ApiHarness.StatusAsync(deactivated, HttpStatusCode.NoContent);
        using var inactive = await worker.GetAsync(path);
        await ApiHarness.StatusAsync(inactive, HttpStatusCode.Forbidden); Assert.True(inactive.Headers.CacheControl!.NoStore);
    }
}
