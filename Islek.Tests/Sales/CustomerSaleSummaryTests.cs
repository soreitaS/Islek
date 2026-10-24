using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class CustomerSaleSummaryTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Customer_summary_keeps_sale_snapshots_and_current_settlement_without_internal_data_or_writes()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = await db.Parties.SingleAsync(); var product = await db.Products.SingleAsync(); var originalName = product.Name;
        var date = new DateOnly(2026, 10, 20); var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service); db.Products.Add(service); await db.SaveChangesAsync();
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, "PRIVATE-PURCHASE", [new(product.Id, 10, 70, 20, PriceMode.TaxExclusive)]));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, "PRIVATE-SALE-NOTE",
            [new(product.Id, 2, 120, 20, PriceMode.TaxInclusive), new(service.Id, 1, 50, 0, PriceMode.TaxExclusive)]))).Sale;
        var query = new CustomerSaleSummaryQuery(db); var initial = (await query.ReadAsync(sale.Id))!;
        Assert.Equal(290, initial.TotalAmount); Assert.Equal(290, initial.RemainingAmount); Assert.Empty(initial.Payments); Assert.Empty(initial.Returns); Assert.Empty(initial.Refunds);
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(240, PaymentMethod.Bank, date, "PRIVATE-PAYMENT-NOTE", bank));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(date.AddDays(1), "PRIVATE-RETURN-REASON", [new(sale.Lines.Single(x => x.ProductId == seed.ProductId).Id, 1)]));
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(20, PaymentMethod.Bank, date.AddDays(1), "PRIVATE-REFUND-NOTE", bank));
        product.Rename("Yeni kart adı"); product.SetSellingPrice(999, 10, PriceMode.TaxExclusive); await db.SaveChangesAsync();
        var stockCount = await db.StockMovements.CountAsync(); var partyCount = await db.PartyMovements.CountAsync(); var accountCount = await db.AccountMovements.CountAsync();
        var result = (await query.ReadAsync(sale.Id))!;
        Assert.Equal(sale.Number, result.Number); Assert.Equal(party.Name, result.CustomerName); Assert.Equal(party.Code, result.CustomerCode);
        Assert.Equal(250, result.NetAmount); Assert.Equal(40, result.TaxAmount); Assert.Equal(290, result.TotalAmount); Assert.Equal(120, result.ReturnedAmount); Assert.Equal(170, result.AdjustedTotalAmount);
        Assert.Equal(240, result.PaidAmount); Assert.Equal(20, result.RefundedAmount); Assert.Equal(220, result.NetPaidAmount); Assert.Equal(0, result.RemainingAmount); Assert.Equal(50, result.RefundDueAmount);
        Assert.Equal(originalName, result.Lines[0].Name); Assert.Equal(120, result.Lines[0].UnitPrice); Assert.Equal(1, result.Lines[0].ReturnedQuantity); Assert.Equal(2, result.Lines.Count);
        Assert.Equal(240, Assert.Single(result.Payments).Amount); Assert.Equal(120, Assert.Single(result.Returns).TotalAmount); Assert.Equal(1, Assert.Single(result.Returns[0].Lines).Quantity); Assert.Equal(20, Assert.Single(result.Refunds).Amount);
        var json = JsonSerializer.SerializeToElement(result, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        AssertSafeContract(json); Assert.DoesNotContain("PRIVATE-", json.ToString()); Assert.DoesNotContain(seed.UserId.ToString(), json.ToString()); Assert.DoesNotContain(bank.ToString(), json.ToString());
        Assert.Equal(stockCount, await db.StockMovements.CountAsync()); Assert.Equal(partyCount, await db.PartyMovements.CountAsync()); Assert.Equal(accountCount, await db.AccountMovements.CountAsync());
        var other = await database.SeedTenantAsync(); await using var foreign = database.Context(other.TenantId);
        Assert.Null(await new CustomerSaleSummaryQuery(foreign).ReadAsync(sale.Id)); await using var noTenant = database.Context(null); Assert.Null(await new CustomerSaleSummaryQuery(noTenant).ReadAsync(sale.Id)); Assert.Null(await query.ReadAsync(Guid.NewGuid()));
    }

    [PostgresFact]
    public async Task Summary_includes_all_one_hundred_lines_and_more_than_one_hundred_payment_records()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId); var party = await db.Parties.SingleAsync();
        var product = new Product(Guid.NewGuid(), seed.TenantId, "S", "Hizmet", kind: ProductKind.Service); db.Products.Add(product); await db.SaveChangesAsync(); var date = new DateOnly(2026, 10, 20);
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, null,
            Enumerable.Range(0, 100).Select(_ => new SaleLineInput(product.Id, 1, 2, 0, PriceMode.TaxExclusive)).ToArray()))).Sale;
        for (var i = 0; i < 120; i++) await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(1, PaymentMethod.Cash, date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)));
        var summary = (await new CustomerSaleSummaryQuery(db).ReadAsync(sale.Id))!;
        Assert.Equal(100, summary.Lines.Count); Assert.Equal(Enumerable.Range(1, 100), summary.Lines.Select(x => x.Position)); Assert.Equal(120, summary.Payments.Count); Assert.Equal(120, summary.PaidAmount); Assert.Equal(80, summary.RemainingAmount);
    }

    [PostgresFact]
    public async Task Json_and_html_are_owner_only_isolated_uncached_and_encode_customer_text()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        const string malicious = "<img src=x onerror=alert(1)>";
        var tenant = await ApiHarness.CreateTenantAsync(owner, malicious); await ApiHarness.AddEmployeeAsync(owner, tenant, user); var root = $"/api/v1/tenants/{tenant}";
        using var p = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "S", name = malicious, kind = "Service", unitPrice = 0.3333m, taxRate = 20, priceMode = "TaxExclusive" }); await ApiHarness.StatusAsync(p, HttpStatusCode.Created); var product = (await p.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var c = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = malicious, isCustomer = true, isSupplier = false }); await ApiHarness.StatusAsync(c, HttpStatusCode.Created); var customer = (await c.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var s = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = customer, operationDate = "2026-10-20", reference = "PRIVATE-NOTE", lines = new[] { new { productId = product, quantity = 3, unitPrice = 0.3333m, taxRate = 20, priceMode = "TaxExclusive" } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(s, HttpStatusCode.Created); var sale = (await s.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var path = root + $"/sales/{sale}/summary";
        foreach (var suffix in new[] { "", "/print" }) {
            using var noAuth = await anonymous.GetAsync(path + suffix); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
            using var denied = await employee.GetAsync(path + suffix); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
            using var success = await owner.GetAsync(path + suffix); await ApiHarness.StatusAsync(success, HttpStatusCode.OK); Assert.True(success.Headers.CacheControl!.NoStore);
            var body = await success.Content.ReadAsStringAsync(); Assert.DoesNotContain("PRIVATE-NOTE", body); Assert.DoesNotContain("unitCost", body); Assert.DoesNotContain("netCost", body); Assert.DoesNotContain("requestHash", body);
            if (suffix == "") { Assert.Equal("application/json", success.Content.Headers.ContentType!.MediaType); AssertSafeContract(await success.Content.ReadFromJsonAsync<JsonElement>()); }
            else {
                Assert.Equal("text/html", success.Content.Headers.ContentType!.MediaType); Assert.Contains("Satış özeti — resmî fatura değildir.", body);
                Assert.DoesNotContain("<img", body); Assert.Contains("&lt;img", body); Assert.Contains("0,3333 TL", body); Assert.Contains("/assets/sale-summary.css", body); Assert.Contains("/assets/sale-summary.js", body);
                Assert.Equal("noindex, noarchive", Assert.Single(success.Headers.GetValues("X-Robots-Tag")));
            }
        }
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        foreach (var suffix in new[] { "", "/print" }) {
            using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/sales/{sale}/summary" + suffix); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
            using var missing = await owner.GetAsync(root + $"/sales/{Guid.NewGuid()}/summary" + suffix); await ApiHarness.StatusAsync(missing, HttpStatusCode.NotFound);
        }
    }

    private static void AssertSafeContract(JsonElement value)
    {
        var forbidden = new[] { "unitCost", "netCost", "grossProfit", "profit", "margin", "requestHash", "createdByUserId", "createdByName", "accountId", "accountCode", "accountName", "reference", "reason", "tenantId" };
        if (value.ValueKind == JsonValueKind.Object) foreach (var property in value.EnumerateObject()) { Assert.DoesNotContain(property.Name, forbidden); AssertSafeContract(property.Value); }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) AssertSafeContract(item);
    }
}
