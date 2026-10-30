using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Identity;

public sealed class CashierPermissionTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode status)
    {
        using (response) { await ApiHarness.StatusAsync(response, status); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
    }
    private static async Task<JsonElement> Member(HttpClient owner, string root, Guid id) =>
        (await owner.GetFromJsonAsync<JsonElement>(root + "/memberships")).EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
    private static object Permissions(JsonElement member, bool collect = true, bool credit = false, bool returns = false, bool refunds = false, bool prices = false, decimal discount = 0, string role = "Cashier") =>
        new { role, canCollectPayments = collect, canSellOnCredit = credit, canReturnSales = returns, canRefundSales = refunds, canChangeSalePrices = prices, maxDiscountPercent = discount, version = member.GetProperty("version").GetUInt32(), reason = "Kasiyer görevi" };
    private static async Task Set(HttpClient owner, string root, Guid member, bool collect = true, bool credit = false, bool returns = false, bool refunds = false, bool prices = false, decimal discount = 0, string role = "Cashier") =>
        await Json(await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/memberships/{member}/sales-permissions", Permissions(await Member(owner, root, member), collect, credit, returns, refunds, prices, discount, role)), HttpStatusCode.OK);
    private static object Sale(Guid product, Guid account, Guid? customer = null, decimal price = 100, decimal tax = 20, string mode = "TaxInclusive", string discountKind = "None", decimal discount = 0) =>
        new { customerId = customer ?? Guid.Empty, useGeneralCustomer = customer is null, operationDate = "2026-10-26", lines = new[] { new { productId = product, quantity = 1, unitPrice = price, taxRate = tax, priceMode = mode, discountKind, discountValue = discount, discountReason = discount == 0 ? null : "Kampanya" } }, immediatePayment = account == Guid.Empty ? null : new { accountId = account, method = "Cash" } };
    private static async Task<Guid> Product(HttpClient owner, string root) => (await Json(await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "CASHIER", name = "Hizmet", kind = "Service", unitPrice = 100, taxRate = 20, priceMode = "TaxInclusive" }), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    [PostgresFact]
    public async Task Cashier_sees_only_own_sales_and_safe_accounts_and_cannot_read_owner_financial_data()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var cashier = app.Client(); using var other = app.Client();
        await ApiHarness.RegisterAsync(owner); var uid = await ApiHarness.RegisterAsync(cashier); var otherUid = await ApiHarness.RegisterAsync(other);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        var mid = await ApiHarness.AddEmployeeAsync(owner, tenant, uid); var otherMid = await ApiHarness.AddEmployeeAsync(owner, tenant, otherUid);
        await Set(owner, root, mid); await Set(owner, root, otherMid, returns: true, refunds: true);
        var product = await Product(owner, root); var account = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash");
        var body = Sale(product, account); var key = Guid.NewGuid();
        var sale = await Json(await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", body, key), HttpStatusCode.Created);
        var ownerSale = await Json(await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", body, Guid.NewGuid()), HttpStatusCode.Created);
        var id = sale.GetProperty("id").GetGuid(); var ownerId = ownerSale.GetProperty("id").GetGuid();
        Assert.Equal(uid, sale.GetProperty("createdByUserId").GetGuid());
        Assert.Single((await cashier.GetFromJsonAsync<JsonElement>(root + "/sales")).EnumerateArray());
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>(root + "/sales")).EnumerateArray());
        foreach (var suffix in new[] { "", "/payments", "/returns", "/refunds", "/summary", "/summary/print" }) {
            using var denied = await other.GetAsync(root + $"/sales/{id}" + suffix); await ApiHarness.StatusAsync(denied, HttpStatusCode.NotFound);
            using var visible = await cashier.GetAsync(root + $"/sales/{id}" + suffix); await ApiHarness.StatusAsync(visible, HttpStatusCode.OK);
            using var hidden = await cashier.GetAsync(root + $"/sales/{ownerId}" + suffix); await ApiHarness.StatusAsync(hidden, HttpStatusCode.NotFound);
        }
        var accounts = await cashier.GetFromJsonAsync<JsonElement>(root + "/sales/available-accounts");
        Assert.Single(accounts.GetProperty("entries").EnumerateArray());
        var fields = accounts.GetProperty("entries")[0].EnumerateObject().Select(x => x.Name).Order().ToArray();
        Assert.Equal(new[] { "code", "id", "kind", "name", "openingDate" }, fields);
        foreach (var path in new[] { "/financial-accounts", "/memberships", "/goods-receipts", "/sales/customer-balances", "/sales/receivables", "/reports/sales", "/reports/profitability", "/business-expenses" }) {
            using var denied = await cashier.GetAsync(root + path); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        }
        using var replay = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", body, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        using var otherReplay = await ApiHarness.SendAsync(other, HttpMethod.Post, root + "/sales", body, key); await ApiHarness.StatusAsync(otherReplay, HttpStatusCode.Forbidden);
        using var ret = await ApiHarness.SendAsync(other, HttpMethod.Post, root + $"/sales/{id}/returns", new { operationDate = "2026-10-26", reason = "İade", lines = new[] { new { saleLineId = sale.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity = 1 } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(ret, HttpStatusCode.Forbidden);
        Assert.DoesNotContain("cost", sale.ToString().ToLowerInvariant());
    }

    [PostgresFact]
    public async Task Price_tax_discount_and_credit_limits_are_enforced_on_server_and_can_be_granted_individually()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var cashier = app.Client();
        await ApiHarness.RegisterAsync(owner); var uid = await ApiHarness.RegisterAsync(cashier); var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        var mid = await ApiHarness.AddEmployeeAsync(owner, tenant, uid); await Set(owner, root, mid, discount: 10);
        var product = await Product(owner, root); var account = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash");
        foreach (var invalid in new[] { Sale(product, account, price: 90), Sale(product, account, tax: 0), Sale(product, account, mode: "TaxExclusive"), Sale(product, account, discountKind: "Percentage", discount: 10.01m), Sale(product, account, discountKind: "Amount", discount: 10.01m) }) {
            using var response = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", invalid, Guid.NewGuid()); await ApiHarness.StatusAsync(response, HttpStatusCode.Forbidden);
        }
        await using (var db = database.Context(tenant)) { Assert.Empty(await db.Sales.ToListAsync()); Assert.Empty(await db.SalePayments.ToListAsync()); Assert.Empty(await db.SaleOutbox.ToListAsync()); Assert.Empty(await db.Parties.Where(x => x.IsGeneralCustomer).ToListAsync()); }
        foreach (var kind in new[] { "Percentage", "Amount" }) {
            var sale = await Json(await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", Sale(product, account, discountKind: kind, discount: 10), Guid.NewGuid()), HttpStatusCode.Created);
            Assert.Equal(90, sale.GetProperty("totalAmount").GetDecimal());
        }
        var party = await Json(await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C1", name = "Müşteri", isCustomer = true }), HttpStatusCode.Created);
        var customer = party.GetProperty("id").GetGuid();
        using var noCredit = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", Sale(product, Guid.Empty, customer), Guid.NewGuid()); await ApiHarness.StatusAsync(noCredit, HttpStatusCode.Forbidden);
        await Set(owner, root, mid, collect: false, credit: true, prices: true);
        var credit = await Json(await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", Sale(product, Guid.Empty, customer, price: 50), Guid.NewGuid()), HttpStatusCode.Created);
        var id = credit.GetProperty("id").GetGuid();
        var payment = new { amount = 50, method = "Cash", accountId = account, operationDate = "2026-10-26" };
        using var deniedPayment = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + $"/sales/{id}/payments", payment, Guid.NewGuid()); await ApiHarness.StatusAsync(deniedPayment, HttpStatusCode.Forbidden);
        using var deniedCheckout = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", Sale(product, account), Guid.NewGuid()); await ApiHarness.StatusAsync(deniedCheckout, HttpStatusCode.Forbidden);
        await Set(owner, root, mid, collect: true, credit: true, returns: true);
        await Json(await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + $"/sales/{id}/payments", payment, Guid.NewGuid()), HttpStatusCode.Created);
        var ret = new { operationDate = "2026-10-26", reason = "İade", lines = new[] { new { saleLineId = credit.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity = 1 } } };
        await Json(await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + $"/sales/{id}/returns", ret, Guid.NewGuid()), HttpStatusCode.Created);
        using var deniedRefund = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + $"/sales/{id}/refunds", payment, Guid.NewGuid()); await ApiHarness.StatusAsync(deniedRefund, HttpStatusCode.Forbidden);
        await Set(owner, root, mid, refunds: true);
        await Json(await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + $"/sales/{id}/refunds", payment, Guid.NewGuid()), HttpStatusCode.Created);
        await using var check = database.Context(tenant); Assert.Equal(0, await check.PartyMovements.Where(x => x.PartyId == customer).SumAsync(x => x.Amount));
    }

    [PostgresFact]
    public async Task Owner_only_versioned_permissions_are_audited_and_revocation_applies_to_existing_cookie()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var cashier = app.Client(); using var outsider = app.Client();
        await ApiHarness.RegisterAsync(owner); var uid = await ApiHarness.RegisterAsync(cashier); await ApiHarness.RegisterAsync(outsider);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}"; var mid = await ApiHarness.AddEmployeeAsync(owner, tenant, uid);
        var before = await Member(owner, root, mid); var path = root + $"/memberships/{mid}/sales-permissions";
        using var self = await ApiHarness.SendAsync(cashier, HttpMethod.Put, path, Permissions(before)); await ApiHarness.StatusAsync(self, HttpStatusCode.Forbidden);
        await Set(owner, root, mid, discount: 10);
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, Permissions(before)); await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict);
        await Set(owner, root, mid, discount: 10); // No-op should not add an audit row.
        var history = await owner.GetFromJsonAsync<JsonElement>(path + "/history"); Assert.Single(history.EnumerateArray());
        foreach (var bad in new[] { Permissions(await Member(owner, root, mid), role: "Owner"), Permissions(await Member(owner, root, mid), collect: false), Permissions(await Member(owner, root, mid), discount: 10.001m) }) {
            using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, bad); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        var otherTenant = await ApiHarness.CreateTenantAsync(outsider); using var cross = await ApiHarness.SendAsync(outsider, HttpMethod.Put, $"/api/v1/tenants/{otherTenant}/memberships/{mid}/sales-permissions", Permissions(await Member(owner, root, mid))); await ApiHarness.StatusAsync(cross, HttpStatusCode.NotFound);
        var product = await Product(owner, root); var account = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"); var key = Guid.NewGuid(); var body = Sale(product, account);
        await Json(await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", body, key), HttpStatusCode.Created);
        using var removed = await ApiHarness.SendAsync(owner, HttpMethod.Delete, root + $"/memberships/{mid}"); await ApiHarness.StatusAsync(removed, HttpStatusCode.NoContent);
        using var revoked = await ApiHarness.SendAsync(cashier, HttpMethod.Post, root + "/sales", body, key); await ApiHarness.StatusAsync(revoked, HttpStatusCode.Forbidden);
        await ApiHarness.AddEmployeeAsync(owner, tenant, uid);
        var current = await Member(owner, root, mid); Assert.Equal("Employee", current.GetProperty("role").GetString()); Assert.False(current.GetProperty("canCollectPayments").GetBoolean()); Assert.Equal(0, current.GetProperty("maxDiscountPercent").GetDecimal());
        using var noRole = await cashier.GetAsync(root + "/sales"); await ApiHarness.StatusAsync(noRole, HttpStatusCode.Forbidden);
        await using var db = database.Context(tenant); Assert.Equal(2, await db.MembershipAccessChanges.CountAsync()); Assert.Single(await db.Sales.ToListAsync());
        await using var otherDb = database.Context(otherTenant); Assert.Empty(await otherDb.MembershipAccessChanges.IgnoreQueryFilters().ToListAsync());
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE islek.membership_access_changes SET reason='tampered'"));
    }
}
