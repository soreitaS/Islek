using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Sharing;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class DiscountCalculatorTests
{
    [Theory]
    [InlineData(PriceMode.TaxInclusive, DiscountKind.Percentage, 10, 180, 36, 216, 20)]
    [InlineData(PriceMode.TaxInclusive, DiscountKind.Amount, 24, 180, 36, 216, 20)]
    [InlineData(PriceMode.TaxExclusive, DiscountKind.Percentage, 10, 216, 43.2, 259.2, 24)]
    [InlineData(PriceMode.TaxExclusive, DiscountKind.Amount, 24, 216, 43.2, 259.2, 24)]
    public void Discount_is_applied_to_the_line_before_tax_and_net_reduction_is_comparable(PriceMode mode,
        DiscountKind kind, double value, double net, double tax, double total, double netDiscount)
    {
        var result = SaleCalculator.CalculateLine(2, 120, 20, mode, kind, (decimal)value);
        Assert.Equal((decimal)net, result.NetAmount); Assert.Equal((decimal)tax, result.TaxAmount);
        Assert.Equal((decimal)total, result.TotalAmount); Assert.Equal(24, result.DiscountAmount);
        Assert.Equal((decimal)netDiscount, result.DiscountNetAmount);
    }
    [Fact]
    public void Legacy_shared_line_snapshot_without_discount_fields_still_opens()
    {
        const string legacy = """{"position":1,"sku":"OLD","name":"Eski ürün","unit":"Adet","quantity":1,"unitPrice":120,"taxRate":20,"priceMode":"TaxInclusive","netAmount":100,"taxAmount":20,"totalAmount":120,"returnedQuantity":0}""";
        var line = JsonSerializer.Deserialize<CustomerSaleLine>(legacy, SaleShareTokens.JsonOptions)!;
        Assert.Equal(DiscountKind.None, line.DiscountKind); Assert.Equal(0, line.DiscountAmount); Assert.Equal(120, line.TotalAmount);
    }

    [Fact]
    public void Fractional_rounding_free_lines_and_invalid_discounts_are_explicit()
    {
        var fractional = SaleCalculator.CalculateLine(0.1234m, 12.3456m, 20, PriceMode.TaxInclusive, DiscountKind.Percentage, 12.5m);
        Assert.Equal(0.19m, fractional.DiscountAmount); Assert.Equal(1.33m, fractional.TotalAmount);
        Assert.Equal(1.11m, fractional.NetAmount); Assert.Equal(0.16m, fractional.DiscountNetAmount);
        Assert.Equal(0, SaleCalculator.CalculateLine(1, 120, 20, PriceMode.TaxInclusive, DiscountKind.Percentage, 100).TotalAmount);
        foreach (var (kind, value) in new[] { (DiscountKind.None, 1m), (DiscountKind.Percentage, 0m), (DiscountKind.Percentage, 101m),
            (DiscountKind.Amount, 120.01m), (DiscountKind.Amount, -1m), (DiscountKind.Percentage, 1.001m), ((DiscountKind)99, 1m) })
            Assert.Throws<ArgumentException>(() => SaleCalculator.CalculateLine(1, 120, 20, PriceMode.TaxInclusive, kind, value));
    }
}

public sealed class SaleDiscountTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 24);
    [PostgresFact]
    public async Task Discounted_checkout_returns_and_reports_use_original_discounted_amounts_and_exact_residuals()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 3, 12, 20, PriceMode.TaxInclusive)]));
        var input = new PostSale(party, Date, null, [new(seed.ProductId, 3, 120, 20, PriceMode.TaxInclusive, DiscountKind.Amount, 0.01m, "Özel müşteri indirimi")],
            ImmediatePayment: new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash), PaymentMethod.Cash));
        var key = Guid.NewGuid(); var sale = (await new SaleService(db).PostAsync(key, seed.UserId, input)).Sale;
        var line = Assert.Single(sale.Lines); Assert.Equal(359.99m, sale.TotalAmount);
        Assert.Equal(sale.TotalAmount, (await db.SalePayments.SingleAsync()).Amount);
        Assert.Equal(30, line.NetCost); Assert.Equal(299.99m, line.NetAmount); Assert.Equal(0.01m, line.DiscountNetAmount);
        var report = await new SalesReportQuery(db).ReadAsync(); Assert.Equal(269.99m, report.Totals.GrossProfit); Assert.Equal(0.01m, report.Totals.NetDiscountAmount);
        Assert.True((await new SaleService(db).PostAsync(key, seed.UserId, input)).Replayed);
        await Assert.ThrowsAsync<SaleConflictException>(() => new SaleService(db).PostAsync(key, seed.UserId,
            input with { Lines = [input.Lines[0] with { DiscountValue = 0.02m }] }));
        await Assert.ThrowsAsync<SaleConflictException>(() => new SaleService(db).PostAsync(key, seed.UserId,
            input with { Lines = [input.Lines[0] with { DiscountReason = "Farklı neden" }] }));
        for (var i = 0; i < 3; i++) await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Date, "Kısmi iade", [new(line.Id, 1)]));
        var returns = await db.SaleReturnLines.OrderBy(x => x.CreatedAtUtc).ToListAsync();
        Assert.Equal(line.TotalAmount, returns.Sum(x => x.TotalAmount)); Assert.Equal(line.NetAmount, returns.Sum(x => x.NetAmount));
        Assert.Equal(line.TaxAmount, returns.Sum(x => x.TaxAmount)); Assert.Equal(line.DiscountAmount, returns.Sum(x => x.DiscountAmount));
        Assert.Equal(line.DiscountNetAmount, returns.Sum(x => x.DiscountNetAmount)); Assert.Equal(30, returns.Sum(x => x.NetCost));
        Assert.All(returns, r => Assert.Equal("Özel müşteri indirimi", r.DiscountReason));
        Assert.Equal(3, await db.StockMovements.SumAsync(x => x.Quantity));
        var settled = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync(); Assert.Equal(359.99m, settled.RefundDueAmount);
        var finalReport = await new SalesReportQuery(db).ReadAsync(); Assert.Equal(0, finalReport.Totals.NetDiscountAmount); Assert.Equal(0, finalReport.Totals.GrossProfit);
        var summary = await new CustomerSaleSummaryQuery(db).ReadAsync(sale.Id);
        Assert.Equal(0.01m, Assert.Single(summary!.Lines).DiscountAmount);
        Assert.DoesNotContain("Özel müşteri indirimi", JsonSerializer.Serialize(summary, SaleShareTokens.JsonOptions));
    }

    [PostgresFact]
    public async Task Missing_reason_invalid_values_and_zero_total_checkout_leave_no_records()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var setup = database.Context(seed.TenantId);
        var product = await setup.Products.SingleAsync();
        var party = (await setup.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(setup).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(product.Id, 5, 1, 0, PriceMode.TaxExclusive)]));
        var baseLine = new SaleLineInput(product.Id, 1, 120, 20, PriceMode.TaxInclusive, DiscountKind.Percentage, 10, "Kampanya");
        foreach (var invalid in new[] { baseLine with { DiscountReason = null }, baseLine with { DiscountReason = " " },
            baseLine with { DiscountValue = 100.01m }, baseLine with { DiscountKind = DiscountKind.Amount, DiscountValue = 120.01m },
            baseLine with { DiscountKind = DiscountKind.None }, baseLine with { DiscountKind = DiscountKind.None, DiscountValue = 0 },
            baseLine with { DiscountReason = new string('x', 501) }, baseLine with { DiscountValue = 100 } }) {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                new(Guid.Empty, Date, null, [invalid], UseGeneralCustomer: true, ImmediatePayment: new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash), PaymentMethod.Cash))));
        }
        await using var check = database.Context(seed.TenantId);
        Assert.Empty(await check.Sales.ToListAsync()); Assert.Empty(await check.SalePayments.ToListAsync());
        Assert.Empty(await check.Parties.Where(x => x.IsGeneralCustomer).ToListAsync()); Assert.Equal(5, await check.StockMovements.SumAsync(x => x.Quantity));
    }

    [PostgresFact]
    public async Task Api_captures_discount_reason_for_owner_but_excludes_it_from_public_summaries()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        using var p = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "DISC", name = "İndirimli hizmet", kind = "Service", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" });
        var id = (await p.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var account = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash");
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { useGeneralCustomer = true, operationDate = "2026-10-24",
            immediatePayment = new { accountId = account, method = "Cash" }, lines = new[] { new { productId = id, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive", discountKind = "Percentage", discountValue = 10, discountReason = "PRIVATE-DISCOUNT-REASON" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        var sale = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(216, sale.GetProperty("paidAmount").GetDecimal());
        Assert.Equal("PRIVATE-DISCOUNT-REASON", sale.GetProperty("lines")[0].GetProperty("discountReason").GetString());
        var saleId = sale.GetProperty("id").GetGuid();
        var summary = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{saleId}/summary");
        Assert.Equal(24, summary.GetProperty("lines")[0].GetProperty("discountAmount").GetDecimal());
        Assert.DoesNotContain("PRIVATE-DISCOUNT-REASON", summary.GetRawText());
        using var print = await owner.GetAsync(root + $"/sales/{saleId}/summary/print"); await ApiHarness.StatusAsync(print, HttpStatusCode.OK);
        var html = await print.Content.ReadAsStringAsync(); Assert.Contains("İskonto", System.Net.WebUtility.HtmlDecode(html)); Assert.DoesNotContain("PRIVATE-DISCOUNT-REASON", html);
    }
}
