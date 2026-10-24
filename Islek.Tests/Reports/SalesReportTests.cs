using System.Net;
using System.Net.Http.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Sales;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Reports;

public sealed class SalesReportTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Report_uses_original_costs_return_dates_services_and_tenant_isolation()
    {
        var seed = await database.SeedTenantAsync(); var other = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId); var party = await db.Parties.SingleAsync();
        var date = new DateOnly(2026, 10, 18);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(service); await db.SaveChangesAsync();
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, null,
            [new(seed.ProductId, 10, 70, 20, PriceMode.TaxExclusive)]));
        var (sale, _) = await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, null,
            [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive), new(service.Id, 1, 50, 0, PriceMode.TaxExclusive)]));
        var query = new SalesReportQuery(db); var before = await query.ReadAsync(date, date);
        Assert.Equal(250, before.Totals.NetSales); Assert.Equal(140, before.Totals.NetCost); Assert.Equal(110, before.Totals.GrossProfit); Assert.Equal(44, before.Totals.GrossMarginPercent);
        Assert.Equal(seed.ProductId, before.Products[0].ProductId); Assert.Equal(0, before.Products[1].Amounts.NetCost);
        // Later receipt changes the moving average, but historical sales and returns retain their original costs.
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date.AddDays(1), null,
            [new(seed.ProductId, 10, 170, 20, PriceMode.TaxExclusive)]));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(date.AddDays(1), "İade", [new(sale.Lines.Single(x => x.ProductId == seed.ProductId).Id, 1)]));
        var all = await query.ReadAsync(); Assert.Equal(150, all.Totals.NetSales); Assert.Equal(70, all.Totals.NetCost); Assert.Equal(80, all.Totals.GrossProfit); Assert.Equal(20, all.Totals.NetTax); Assert.Equal(170, all.Totals.TotalIncludingTax);
        Assert.Equal(250, (await query.ReadAsync(date, date)).Totals.NetSales);
        var returnsOnly = await query.ReadAsync(date.AddDays(1), date.AddDays(1));
        Assert.Equal(-100, returnsOnly.Totals.NetSales); Assert.Equal(-70, returnsOnly.Totals.NetCost); Assert.Equal(-30, returnsOnly.Totals.GrossProfit); Assert.Null(returnsOnly.Totals.GrossMarginPercent); Assert.Equal(-1, Assert.Single(returnsOnly.Products).NetQuantity);
        var empty = await query.ReadAsync(date.AddDays(2)); Assert.Equal(0, empty.Totals.NetSales); Assert.Null(empty.Totals.GrossMarginPercent); Assert.Empty(empty.Products);
        await using var foreign = database.Context(other.TenantId); Assert.Empty((await new SalesReportQuery(foreign).ReadAsync()).Products);
        await using var noTenant = database.Context(null); Assert.Empty((await new SalesReportQuery(noTenant).ReadAsync()).Products);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(date, date.AddDays(-1)));
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(limit: 101));
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(offset: -1));
    }

    [PostgresFact]
    public async Task Product_pages_include_all_products_and_totals_are_not_paginated()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var party = await db.Parties.SingleAsync(); var date = new DateOnly(2026, 10, 19);
        for (var batch = 0; batch < 2; batch++)
        {
            var products = Enumerable.Range(batch * 60, 60).Select(i => new Product(Guid.NewGuid(), seed.TenantId, $"S-{i:D3}", "Hizmet", kind: ProductKind.Service)).ToList();
            db.Products.AddRange(products); await db.SaveChangesAsync();
            await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, null, products.Select(p => new SaleLineInput(p.Id, 1, 10, 0, PriceMode.TaxExclusive)).ToList()));
        }
        var ids = new List<Guid>(); var query = new SalesReportQuery(db);
        for (var offset = 0; offset < 120; offset += 50)
        {
            var page = await query.ReadAsync(offset: offset); Assert.Equal(120, page.TotalCount); Assert.Equal(1200, page.Totals.GrossProfit);
            Assert.Equal(offset < 100, page.HasMore); ids.AddRange(page.Products.Select(x => x.ProductId));
            Assert.Equal(page.Products, (await query.ReadAsync(offset: offset)).Products);
        }
        Assert.Equal(120, ids.Distinct().Count()); Assert.Empty((await query.ReadAsync(offset: int.MaxValue)).Products);
    }

    [PostgresFact]
    public async Task Api_requires_active_owner_and_valid_dates_and_disables_cache()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var path = $"/api/v1/tenants/{tenant}/reports/sales";
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var success = await owner.GetAsync(path); await ApiHarness.StatusAsync(success, HttpStatusCode.OK); Assert.True(success.Headers.CacheControl!.NoStore);
        var result = await success.Content.ReadFromJsonAsync<SalesReport>(); Assert.Equal(0, result!.Totals.GrossProfit);
        foreach (var query in new[] { "?from=2026-10-20&to=2026-10-19", "?from=invalid", "?from=1999-01-01", "?to=2101-01-01", "?from=2101-01-01", "?to=1999-01-01", "?offset=-1", "?limit=0", "?limit=101" })
        {
            using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await employee.GetAsync($"/api/v1/tenants/{other}/reports/sales"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.Forbidden);
    }
}
