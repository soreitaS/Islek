using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Finance;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Reports;

public sealed class ProfitabilityTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Periods_use_historical_costs_operation_dates_and_each_expense_once_excluding_cash_flows()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var party = await db.Parties.SingleAsync(); var date = new DateOnly(2026, 10, 18);
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var pos = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(service); await db.SaveChangesAsync();
        var (receipt, _) = await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, null,
            [new(seed.ProductId, 10, 70, 20, PriceMode.TaxExclusive)]));
        var (sale, _) = await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date, null,
            [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive), new(service.Id, 1, 50, 0, PriceMode.TaxExclusive)]));
        await new BusinessExpenseService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(bank, ExpenseCategory.Rent, 10, date, "Kira"));
        await new AccountTransferService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(pos, bank, 100, date, CommissionAmount: 2));
        var query = new ProfitabilityQuery(db); var first = await query.ReadAsync(date, date);
        Assert.Equal(250, first.Sales.NetSales); Assert.Equal(140, first.Sales.NetCost); Assert.Equal(110, first.Sales.GrossProfit);
        Assert.Equal(12, first.TotalExpenses); Assert.Equal(98, first.PeriodResult); Assert.Equal(39.2m, first.PeriodResultMarginPercent); Assert.Equal(PeriodResultStatus.Profit, first.Status);
        Assert.Equal(new ExpenseCategoryTotal(ExpenseCategory.Rent, 10, 1), Assert.Single(first.ExpenseCategories));
        // Receipts, collections, supplier payments, opening balances and the transfer principal are not profit.
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(290, PaymentMethod.Bank, date, AccountId: bank));
        await new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(840, PaymentMethod.Bank, date, AccountId: bank));
        await new AccountTransferService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(bank, pos, 100, date));
        Assert.Equal(first.PeriodResult, (await query.ReadAsync(date, date)).PeriodResult);
        // A later purchase changes current average cost; the return must still reverse the original 70.
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, date.AddDays(1), null,
            [new(seed.ProductId, 10, 170, 20, PriceMode.TaxExclusive)]));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(date.AddDays(1), "İade", [new(sale.Lines.Single(x => x.ProductId == seed.ProductId).Id, 1)]));
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(120, PaymentMethod.Bank, date.AddDays(1), AccountId: bank));
        await new BusinessExpenseService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(bank, ExpenseCategory.Electricity, 20, date.AddDays(1), "Elektrik"));
        var second = await query.ReadAsync(date.AddDays(1), date.AddDays(1));
        Assert.Equal(-100, second.Sales.NetSales); Assert.Equal(-70, second.Sales.NetCost); Assert.Equal(-30, second.Sales.GrossProfit);
        Assert.Equal(20, second.BusinessExpenseAmount); Assert.Equal(0, second.PosCommissionAmount); Assert.Equal(-50, second.PeriodResult);
        Assert.Equal(PeriodResultStatus.Loss, second.Status); Assert.Null(second.PeriodResultMarginPercent);
        var all = await query.ReadAsync(); Assert.Equal(48, all.PeriodResult); Assert.Equal(32, all.TotalExpenses);
        Assert.Equal(2, all.BusinessExpenseCount); Assert.Equal(1, all.PosCommissionCount);
        Assert.Equal((await new SalesReportQuery(db).ReadAsync()).Totals, all.Sales);
        Assert.Equal(first.PeriodResult, (await query.ReadAsync(date, date)).PeriodResult);
        var empty = await query.ReadAsync(date.AddDays(2)); Assert.Equal(0, empty.PeriodResult); Assert.Null(empty.PeriodResultMarginPercent); Assert.Equal(PeriodResultStatus.BreakEven, empty.Status); Assert.Empty(empty.ExpenseCategories);
        var other = await database.SeedTenantAsync();
        await using var foreign = database.Context(other.TenantId); Assert.Equal(0, (await new ProfitabilityQuery(foreign).ReadAsync()).TotalExpenses); Assert.Equal(0, (await new ProfitabilityQuery(foreign).ReadAsync()).Sales.NetSales);
        await using var noTenant = database.Context(null); Assert.Equal(0, (await new ProfitabilityQuery(noTenant).ReadAsync()).TotalExpenses); Assert.Equal(0, (await new ProfitabilityQuery(noTenant).ReadAsync()).Sales.NetSales);
    }

    [PostgresFact]
    public async Task Totals_cover_more_than_a_page_of_sales_expenses_and_commissions()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank); var pos = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card);
        var party = await db.Parties.SingleAsync(); var date = new DateOnly(2026, 10, 19);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service); db.Products.Add(service); await db.SaveChangesAsync();
        for (var i = 0; i < 120; i++)
        {
            var day = i < 60 ? date : date.AddDays(1);
            await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party.Id, day, null, [new(service.Id, 1, 10, 0, PriceMode.TaxExclusive)]));
            await new BusinessExpenseService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(bank, i % 2 == 0 ? ExpenseCategory.Rent : ExpenseCategory.Electricity, 1, day, "Gider"));
            await new AccountTransferService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(pos, bank, 1, day, CommissionAmount: 0.1m));
        }
        var query = new ProfitabilityQuery(db); var all = await query.ReadAsync();
        Assert.Equal(1200, all.Sales.NetSales); Assert.Equal(120, all.BusinessExpenseAmount); Assert.Equal(12, all.PosCommissionAmount);
        Assert.Equal(120, all.BusinessExpenseCount); Assert.Equal(120, all.PosCommissionCount); Assert.Equal(1068, all.PeriodResult); Assert.Equal(89, all.PeriodResultMarginPercent);
        Assert.Equal(2, all.ExpenseCategories.Count); Assert.All(all.ExpenseCategories, x => { Assert.Equal(60, x.Amount); Assert.Equal(60, x.Count); });
        Assert.Equal(534, (await query.ReadAsync(date, date)).PeriodResult); Assert.Equal(534, (await query.ReadAsync(date.AddDays(1))).PeriodResult);
    }

    [PostgresFact]
    public async Task Api_requires_active_owner_valid_dates_and_disables_cache()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var path = $"/api/v1/tenants/{tenant}/reports/profitability";
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var success = await owner.GetAsync(path); await ApiHarness.StatusAsync(success, HttpStatusCode.OK); Assert.True(success.Headers.CacheControl!.NoStore);
        var result = await success.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(0, result.GetProperty("periodResult").GetDecimal()); Assert.Equal("BreakEven", result.GetProperty("status").GetString());
        foreach (var query in new[] { "?from=2026-10-20&to=2026-10-19", "?from=invalid", "?from=1999-01-01", "?to=2101-01-01", "?from=2101-01-01", "?to=1999-01-01" })
        {
            using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await employee.GetAsync($"/api/v1/tenants/{other}/reports/profitability"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.Forbidden);
    }
}
