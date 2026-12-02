using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Finance;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Reports;

public sealed class DailyOverviewSecurityTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Day = new(2026, 11, 1);
    private static string Path(Guid tenant) => $"/api/v1/tenants/{tenant}/reports/daily?date=2026-11-01";

    private static async Task<JsonElement> ResponseAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        await ApiHarness.StatusAsync(response, expected);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.True(response.Headers.CacheControl?.NoCache);
        Assert.Contains(response.Headers.Pragma, x => x.Name == "no-cache");
        Assert.Null(response.Headers.ETag);
        if (expected == HttpStatusCode.OK)
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("salesNetAmount", body);
        Assert.DoesNotContain("customerCollectionAmount", body);
        Assert.DoesNotContain("moneyOutAmount", body);
        return default;
    }

    [PostgresFact]
    public async Task Only_owner_can_read_even_when_cashier_has_all_sales_permissions_or_tenant_headers_are_forged()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client(); using var worker = app.Client(); using var stranger = app.Client();
        using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner);
        var workerId = await ApiHarness.RegisterAsync(worker);
        await ApiHarness.RegisterAsync(stranger);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        var other = await ApiHarness.CreateTenantAsync(stranger, "Başka işletme");
        var membershipId = await ApiHarness.AddEmployeeAsync(owner, tenant, workerId);
        using (var denied = await worker.GetAsync(Path(tenant)))
            await ResponseAsync(denied, HttpStatusCode.Forbidden);
        await using (var db = database.Context(tenant))
        {
            var member = await db.Memberships.SingleAsync(x => x.Id == membershipId);
            member.ConfigureSalesAccess(MembershipRole.Cashier, true, true, true, true, true, 100);
            await db.SaveChangesAsync();
        }
        using (var cashier = await worker.GetAsync(Path(tenant)))
            await ResponseAsync(cashier, HttpStatusCode.Forbidden);
        using (var noAuth = await anonymous.GetAsync(Path(tenant)))
            await ResponseAsync(noAuth, HttpStatusCode.Unauthorized);
        using (var foreign = await stranger.GetAsync(Path(tenant)))
            await ResponseAsync(foreign, HttpStatusCode.Forbidden);
        using var forged = new HttpRequestMessage(HttpMethod.Get, Path(other) + "&tenantId=" + tenant);
        forged.Headers.Add("X-Tenant-Id", tenant.ToString());
        using (var response = await owner.SendAsync(forged))
            await ResponseAsync(response, HttpStatusCode.Forbidden);
        using (var deactivated = await ApiHarness.SendAsync(owner, HttpMethod.Delete,
                   $"/api/v1/tenants/{tenant}/memberships/{membershipId}"))
            await ApiHarness.StatusAsync(deactivated, HttpStatusCode.NoContent);
        using (var inactive = await worker.GetAsync(Path(tenant)))
            await ResponseAsync(inactive, HttpStatusCode.Forbidden);
    }

    [PostgresFact]
    public async Task Existing_owner_cookie_cannot_keep_access_after_stored_role_or_active_membership_changes()
    {
        using var app = new ApiHarness(database); using var owner = app.Client();
        var user = await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        using (var first = await owner.GetAsync(Path(tenant)))
            await ResponseAsync(first, HttpStatusCode.OK);
        // Simulate an administrative change in this isolated test DB. The product does not expose owner demotion.
        await using var admin = database.Context(tenant, admin: true);
        await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET role = 'Employee' WHERE tenant_id = {tenant} AND user_id = {user}");
        using (var downgraded = await owner.GetAsync(Path(tenant)))
            await ResponseAsync(downgraded, HttpStatusCode.Forbidden);
        await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET role = 'Owner', is_active = false WHERE tenant_id = {tenant} AND user_id = {user}");
        using (var inactive = await owner.GetAsync(Path(tenant)))
            await ResponseAsync(inactive, HttpStatusCode.Forbidden);
        await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET is_active = true WHERE tenant_id = {tenant} AND user_id = {user}");
        using (var restored = await owner.GetAsync(Path(tenant)))
            await ResponseAsync(restored, HttpStatusCode.OK);
    }

    [PostgresFact]
    public async Task Nonzero_totals_follow_route_tenant_on_reused_connections_and_conditional_requests_never_return_304()
    {
        using var app = new ApiHarness(database); using var owner = app.Client();
        var user = await ApiHarness.RegisterAsync(owner);
        var first = await ApiHarness.CreateTenantAsync(owner, "Birinci");
        var second = await ApiHarness.CreateTenantAsync(owner, "İkinci");
        async Task Seed(Guid tenant, decimal price, decimal expense)
        {
            var bank = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank");
            await using var db = database.Context(tenant);
            var service = new Product(Guid.NewGuid(), tenant, "SERVICE", "Hizmet", kind: ProductKind.Service);
            db.Products.Add(service); await db.SaveChangesAsync();
            await new SaleService(db).PostAsync(Guid.NewGuid(), user,
                new(Guid.Empty, Day, null, [new(service.Id, 1, price, 20, PriceMode.TaxExclusive)],
                    UseGeneralCustomer: true, ImmediatePayment: new(bank, PaymentMethod.Bank)));
            await new BusinessExpenseService(db).PostAsync(Guid.NewGuid(), user,
                new(bank, ExpenseCategory.Other, expense, Day, "Gider"));
        }
        await Seed(first, 100, 7); await Seed(second, 200, 11);
        foreach (var (tenant, sales, paid, moneyOut) in new[]
                 { (first, 100m, 120m, 7m), (second, 200m, 240m, 11m), (first, 100m, 120m, 7m) })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Path(tenant));
            request.Headers.Add("X-Tenant-Id", (tenant == first ? second : first).ToString());
            request.Headers.IfNoneMatch.ParseAdd("*");
            request.Headers.IfModifiedSince = DateTimeOffset.UtcNow.AddDays(1);
            using var response = await owner.SendAsync(request);
            var report = await ResponseAsync(response, HttpStatusCode.OK);
            Assert.Equal(sales, report.GetProperty("salesNetAmount").GetDecimal());
            Assert.Equal(paid, report.GetProperty("customerCollectionAmount").GetDecimal());
            Assert.Equal(moneyOut, report.GetProperty("moneyOutAmount").GetDecimal());
        }
        // With filters disabled, PostgreSQL still restricts the runtime role to the current tenant.
        foreach (var tenant in new Guid?[] { first, second, null, first })
        {
            await using var db = database.Context(tenant);
            var expenses = await db.BusinessExpenses.IgnoreQueryFilters().ToListAsync();
            var payments = await db.SalePayments.IgnoreQueryFilters().ToListAsync();
            if (tenant is null) { Assert.Empty(expenses); Assert.Empty(payments); }
            else
            {
                Assert.Equal(tenant, Assert.Single(expenses).TenantId);
                Assert.Equal(tenant, Assert.Single(payments).TenantId);
            }
        }
        using var invalid = await owner.GetAsync(Path(first) + "&date=invalid");
        await ResponseAsync(invalid, HttpStatusCode.BadRequest);
    }
}
