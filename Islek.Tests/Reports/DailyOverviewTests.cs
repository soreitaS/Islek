using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Finance;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Islek.Tests.Reports;

public sealed class DailyOverviewTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Day = new(2026, 11, 1);
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public int Calls { get; private set; }
        public override DateTimeOffset GetUtcNow() => now.AddSeconds(Calls++ * 2);
    }
    private static Clock FixedClock() => new(new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));

    [PostgresFact]
    public async Task Cards_match_contract_with_returns_collections_opening_allocations_and_each_outflow_once()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var pos = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card);
        var opening = (await new PartyOpeningService(db, FixedClock()).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 500, Day.AddDays(-2), 0, "Devir")))!.Value.Entry;
        var receipt = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Day.AddDays(-1), null, [new(seed.ProductId, 20, 50, 20, PriceMode.TaxExclusive)]))).Receipt;
        await new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(1200, PaymentMethod.Bank, Day.AddDays(-1), AccountId: bank));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Day, null, [new(seed.ProductId, 5, 200, 20, PriceMode.TaxExclusive)]))).Sale;
        // Equal independent payments are both real; DISTINCT Amount would lose one.
        for (var i = 0; i < 2; i++)
            await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
                new(450, PaymentMethod.Bank, Day, AccountId: bank));
        var key = Guid.NewGuid();
        var input = new ReceiveCustomerCollection(bank, 300, PaymentMethod.Bank, Day,
            [new(CollectionTarget.Sale, sale.Id, 200), new(CollectionTarget.Opening, opening.Id, 100)]);
        var collections = new CustomerCollectionService(db);
        await collections.PostAsync(customer, key, seed.UserId, input);
        Assert.True((await collections.PostAsync(customer, key, seed.UserId, input))!.Value.Replayed);
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Day, "İade", [new(sale.Lines[0].Id, 1)]));
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(100, PaymentMethod.Bank, Day, AccountId: bank));
        var secondReceipt = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Day, null, [new(seed.ProductId, 10, 20, 20, PriceMode.TaxExclusive)]))).Receipt;
        await new SupplierPaymentService(db).PostAsync(secondReceipt.Id, Guid.NewGuid(), seed.UserId,
            new(200, PaymentMethod.Bank, Day, AccountId: bank));
        await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(Day, "Tedarikçi iadesi", [new(receipt.Lines[0].Id, 1)]));
        await new SupplierRefundService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(40, PaymentMethod.Bank, Day, AccountId: bank));
        await new BusinessExpenseService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(bank, ExpenseCategory.Other, 50, Day, "Gider"));
        var transferKey = Guid.NewGuid();
        var transfer = new PostAccountTransfer(pos, bank, 1000, Day, CommissionAmount: 10);
        var transfers = new AccountTransferService(db);
        await transfers.PostAsync(transferKey, seed.UserId, transfer);
        Assert.True((await transfers.PostAsync(transferKey, seed.UserId, transfer)).Replayed);
        await transfers.PostAsync(Guid.NewGuid(), seed.UserId, new(bank, pos, 100, Day));

        var report = await new DailyOverviewQuery(db, FixedClock()).ReadAsync(Day);
        Assert.Equal(1000, report.SalesNetAmount); Assert.Equal(200, report.ReturnsNetAmount);
        Assert.Equal(200, report.SalesTaxAmount); Assert.Equal(40, report.ReturnsTaxAmount);
        Assert.Equal(800, report.NetSalesAmount); Assert.Equal(1200, report.SalesIncludingTaxAmount);
        Assert.Equal(240, report.ReturnsIncludingTaxAmount); Assert.Equal(960, report.NetSalesIncludingTaxAmount);
        Assert.Equal(1200, report.CustomerCollectionAmount); Assert.Equal(100, report.CustomerRefundAmount);
        Assert.Equal(200, report.SupplierPaymentAmount); Assert.Equal(50, report.BusinessExpenseAmount);
        Assert.Equal(10, report.PosCommissionAmount); Assert.Equal(40, report.SupplierRefundAmount);
        Assert.Equal(360, report.MoneyOutAmount); Assert.Equal(880, report.NetOperatingAccountChangeAmount);
        var movements = new DailyMoneyMovementQuery(db);
        var received = await movements.ReadAsync(Day, DailyMoneyDirection.Collections);
        Assert.Equal(report.CustomerCollectionAmount, received.TotalAmount); Assert.Equal(3, received.TotalCount);
        Assert.Equal(300, Assert.Single(received.Entries, x => x.Source == "CustomerCollection").Amount);
        Assert.Equal(2, received.Entries.Count(x => x.Source == "SalePayment"));
        var outgoing = await movements.ReadAsync(Day, DailyMoneyDirection.Outflows);
        Assert.Equal(report.MoneyOutAmount, outgoing.TotalAmount); Assert.Equal(4, outgoing.TotalCount);
        Assert.Equal(new[] { "BusinessExpense", "PosCommission", "SaleRefund", "SupplierPayment" }, outgoing.Entries.Select(x => x.Source).Order().ToArray());
        Assert.Equal(10, Assert.Single(outgoing.Entries, x => x.Source == "PosCommission").Amount);
        Assert.All(outgoing.Entries, x => Assert.Equal(Day, x.OperationDate));
        Assert.Equal(report.NetOperatingAccountChangeAmount, await db.AccountMovements
            .Where(x => x.OperationDate == Day && x.Source != "Opening").SumAsync(x => x.Amount));
        var sales = (await new SalesReportQuery(db).ReadAsync(Day, Day)).Totals;
        Assert.Equal(sales.NetSales, report.NetSalesAmount); Assert.Equal(sales.TotalIncludingTax, report.NetSalesIncludingTaxAmount);
        var profit = await new ProfitabilityQuery(db).ReadAsync(Day, Day);
        Assert.Equal(profit.BusinessExpenseAmount, report.BusinessExpenseAmount);
        Assert.Equal(profit.PosCommissionAmount, report.PosCommissionAmount);

        // A later return is recognized on its own day; current catalogue values cannot rewrite the sale.
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Day.AddDays(1), "Kalan iade", [new(sale.Lines[0].Id, 4)]));
        var product = await db.Products.SingleAsync(x => x.Id == seed.ProductId);
        product.SetActive(false); await db.SaveChangesAsync();
        Assert.Equal(report, await new DailyOverviewQuery(db, FixedClock()).ReadAsync(Day));
        var later = await new DailyOverviewQuery(db, FixedClock()).ReadAsync(Day.AddDays(1));
        Assert.Equal(-800, later.NetSalesAmount); Assert.Equal(-960, later.NetSalesIncludingTaxAmount);
        Assert.Equal(0, later.CustomerCollectionAmount); Assert.Equal(0, later.MoneyOutAmount);
    }

    [PostgresFact]
    public async Task Mixed_tax_and_discounts_use_posted_cents_and_do_not_reprice_archived_products()
    {
        var seed = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var first = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE-A", "Hizmet A", kind: ProductKind.Service);
        var second = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE-B", "Hizmet B", kind: ProductKind.Service);
        db.Products.AddRange(first, second); await db.SaveChangesAsync();
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(customer, Day, null,
            [new(first.Id, 2, 60, 20, PriceMode.TaxInclusive, DiscountKind.Percentage, 10, "İskonto"),
             new(second.Id, 1, 110, 10, PriceMode.TaxInclusive, DiscountKind.Amount, 11, "İskonto")]))).Sale;
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Day, "Kısmi iade", [new(sale.Lines.Single(x => x.ProductId == first.Id).Id, 1)]));
        first.SetSellingPrice(999, 0, PriceMode.TaxExclusive); second.SetActive(false); await db.SaveChangesAsync();
        var report = await new DailyOverviewQuery(db, FixedClock()).ReadAsync(Day);
        Assert.Equal(180, report.SalesNetAmount); Assert.Equal(27, report.SalesTaxAmount);
        Assert.Equal(45, report.ReturnsNetAmount); Assert.Equal(9, report.ReturnsTaxAmount);
        Assert.Equal(135, report.NetSalesAmount); Assert.Equal(153, report.NetSalesIncludingTaxAmount);
        Assert.Equal(0, report.CustomerCollectionAmount); Assert.Equal(0, report.MoneyOutAmount);
    }

    [PostgresFact]
    public async Task Checkout_split_and_opening_only_collection_are_counted_without_sale_or_allocation_duplicates()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var cash = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash);
        var pos = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card);
        var opening = (await new PartyOpeningService(db, FixedClock()).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 900, Day, 0, "Devir")))!.Value.Entry;
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(service); await db.SaveChangesAsync();
        var saleKey = Guid.NewGuid();
        var sale = new PostSale(Guid.Empty, Day, null, [new(service.Id, 1, 1000, 0, PriceMode.TaxExclusive)],
            UseGeneralCustomer: true, ImmediatePayments: [new(cash, PaymentMethod.Cash, 600), new(pos, PaymentMethod.Card, 400)]);
        await new SaleService(db).PostAsync(saleKey, seed.UserId, sale);
        Assert.True((await new SaleService(db).PostAsync(saleKey, seed.UserId, sale)).Replayed);
        await new CustomerCollectionService(db).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(cash, 900, PaymentMethod.Cash, Day, [new(CollectionTarget.Opening, opening.Id, 900)]));
        var report = await new DailyOverviewQuery(db, FixedClock()).ReadAsync(Day);
        Assert.Equal(1000, report.SalesNetAmount); Assert.Equal(1900, report.CustomerCollectionAmount);
        Assert.Equal(2, await db.SalePayments.CountAsync()); Assert.Equal(0, report.MoneyOutAmount);
        var entries = await new DailyMoneyMovementQuery(db).ReadAsync(Day, DailyMoneyDirection.Collections);
        Assert.Equal(1900, entries.TotalAmount); Assert.Equal(3, entries.TotalCount);
        Assert.Equal(900, Assert.Single(entries.Entries, x => x.Source == "CustomerCollection").Amount);
    }

    [PostgresFact]
    public async Task Totals_include_every_record_and_isolate_tenants_and_dates_including_empty_days()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var pos = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(service); await db.SaveChangesAsync();
        var receipt = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Day, null, [new(seed.ProductId, 101, 2, 0, PriceMode.TaxExclusive)]))).Receipt;
        for (var i = 0; i < 101; i++)
        {
            var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                new(customer, Day, null, [new(service.Id, 1, 12, 20, PriceMode.TaxInclusive)],
                    ImmediatePayment: new(bank, PaymentMethod.Bank)))).Sale;
            await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
                new(Day, "Kısmi hizmet iadesi", [new(sale.Lines[0].Id, 0.5m)]));
            await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
                new(6, PaymentMethod.Bank, Day, AccountId: bank));
            await new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
                new(2, PaymentMethod.Bank, Day, AccountId: bank));
            await new BusinessExpenseService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                new(bank, ExpenseCategory.Rent, 1, Day, "Gider"));
            await new AccountTransferService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                new(pos, bank, 1, Day, CommissionAmount: 0.10m));
        }
        await new PurchaseReturnService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
            new(Day, "Tedarikçiye ürün iadesi", [new(receipt.Lines[0].Id, 101)]));
        for (var i = 0; i < 101; i++)
            await new SupplierRefundService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId,
                new(1, PaymentMethod.Bank, Day, AccountId: bank));
        var query = new DailyOverviewQuery(db, FixedClock());
        var report = await query.ReadAsync(Day);
        Assert.Equal(1010, report.SalesNetAmount); Assert.Equal(202, report.SalesTaxAmount);
        Assert.Equal(505, report.ReturnsNetAmount); Assert.Equal(101, report.ReturnsTaxAmount);
        Assert.Equal(505, report.NetSalesAmount); Assert.Equal(606, report.NetSalesIncludingTaxAmount);
        Assert.Equal(1212, report.CustomerCollectionAmount); Assert.Equal(101, report.BusinessExpenseAmount);
        Assert.Equal(606, report.CustomerRefundAmount); Assert.Equal(202, report.SupplierPaymentAmount);
        Assert.Equal(101, report.SupplierRefundAmount);
        Assert.Equal(10.1m, report.PosCommissionAmount); Assert.Equal(919.1m, report.MoneyOutAmount);
        Assert.Equal(393.9m, report.NetOperatingAccountChangeAmount);
        var sales = (await new SalesReportQuery(db).ReadAsync(Day, Day, limit: 1)).Totals;
        Assert.Equal(sales.SalesNetAmount, report.SalesNetAmount); Assert.Equal(sales.ReturnsNetAmount, report.ReturnsNetAmount);
        Assert.Equal(sales.SalesTaxAmount, report.SalesTaxAmount); Assert.Equal(sales.ReturnsTaxAmount, report.ReturnsTaxAmount);
        Assert.Equal(sales.TotalIncludingTax, report.NetSalesIncludingTaxAmount);
        var profit = await new ProfitabilityQuery(db).ReadAsync(Day, Day);
        Assert.Equal(sales, profit.Sales); Assert.Equal(101, profit.BusinessExpenseCount); Assert.Equal(101, profit.PosCommissionCount);
        Assert.Equal(profit.BusinessExpenseAmount, report.BusinessExpenseAmount); Assert.Equal(profit.PosCommissionAmount, report.PosCommissionAmount);
        Assert.Equal(profit.TotalExpenses, report.MoneyOutAmount - report.CustomerRefundAmount - report.SupplierPaymentAmount);
        Assert.Equal(0, profit.PurchaseReturnAdjustment); Assert.Equal(393.9m, profit.PeriodResult);
        Assert.Equal(report.NetOperatingAccountChangeAmount, await db.AccountMovements
            .Where(x => x.OperationDate == Day && x.Source != "Opening").SumAsync(x => x.Amount));
        foreach (var direction in Enum.GetValues<DailyMoneyDirection>())
        {
            var expectedCount = direction == DailyMoneyDirection.Collections ? 101 : 404;
            var expectedTotal = direction == DailyMoneyDirection.Collections ? report.CustomerCollectionAmount : report.MoneyOutAmount;
            foreach (var limit in new[] { 50, 100 })
            {
                var entries = new List<DailyMoneyMovement>();
                for (var offset = 0; offset < expectedCount; offset += limit)
                {
                    var page = await new DailyMoneyMovementQuery(db).ReadAsync(Day, direction, offset, limit);
                    Assert.Equal(expectedCount, page.TotalCount); Assert.Equal(expectedTotal, page.TotalAmount);
                    Assert.Equal(offset + page.Entries.Count < expectedCount, page.HasMore);
                    Assert.Equal(Math.Min(limit, expectedCount - offset), page.Entries.Count);
                    Assert.All(page.Entries, x => Assert.Equal(Day, x.OperationDate));
                    Assert.Equal(page.Entries, (await new DailyMoneyMovementQuery(db).ReadAsync(Day, direction, offset, limit)).Entries);
                    entries.AddRange(page.Entries);
                }
                Assert.Equal(expectedCount, entries.Select(x => (x.Source, x.Id)).Distinct().Count());
                Assert.Equal(expectedTotal, entries.Sum(x => x.Amount));
                var groups = entries.GroupBy(x => x.Source).ToDictionary(g => g.Key, g => (Count: g.Count(), Amount: g.Sum(x => x.Amount)));
                if (direction == DailyMoneyDirection.Collections)
                    Assert.Equal((101, report.CustomerCollectionAmount), groups["SalePayment"]);
                else
                {
                    Assert.Equal(4, groups.Count);
                    Assert.Equal((101, report.CustomerRefundAmount), groups["SaleRefund"]);
                    Assert.Equal((101, report.SupplierPaymentAmount), groups["SupplierPayment"]);
                    Assert.Equal((101, report.BusinessExpenseAmount), groups["BusinessExpense"]);
                    Assert.Equal((101, report.PosCommissionAmount), groups["PosCommission"]);
                }
            }
            var beyondLast = await new DailyMoneyMovementQuery(db).ReadAsync(Day, direction, int.MaxValue);
            Assert.Empty(beyondLast.Entries); Assert.False(beyondLast.HasMore); Assert.Equal(expectedTotal, beyondLast.TotalAmount);
            Assert.Empty((await new DailyMoneyMovementQuery(db).ReadAsync(Day.AddDays(1), direction)).Entries);
        }
        var empty = await query.ReadAsync(Day.AddDays(1));
        Assert.Equal(0, empty.NetSalesAmount); Assert.Equal(0, empty.CustomerCollectionAmount);
        Assert.Equal(0, empty.MoneyOutAmount); Assert.Equal(0, empty.SupplierRefundAmount);
        var other = await database.SeedTenantAsync();
        await using var foreign = database.Context(other.TenantId);
        Assert.Equal(0, (await new DailyOverviewQuery(foreign, FixedClock()).ReadAsync(Day)).NetSalesAmount);
        Assert.Equal(0, (await new DailyMoneyMovementQuery(foreign).ReadAsync(Day, DailyMoneyDirection.Collections)).TotalAmount);
        await using var none = database.Context(null);
        var noTenant = await new DailyOverviewQuery(none, FixedClock()).ReadAsync(Day);
        Assert.Equal(0, noTenant.CustomerCollectionAmount); Assert.Equal(0, noTenant.MoneyOutAmount);
        Assert.Equal(0, (await new DailyMoneyMovementQuery(none).ReadAsync(Day, DailyMoneyDirection.Outflows)).TotalAmount);
    }

    [PostgresTheory]
    [InlineData("2026-11-01T20:59:59Z", "2026-11-01")]
    [InlineData("2026-11-01T21:00:00Z", "2026-11-02")]
    public async Task Default_day_uses_one_clock_read_and_Istanbul_midnight(string instant, string expectedDay)
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "MIDNIGHT", "Gece yarısı hizmeti", kind: ProductKind.Service);
        db.Products.Add(service); await db.SaveChangesAsync();
        for (var i = 0; i < 2; i++)
        {
            await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                new(customer, Day.AddDays(i), null, [new(service.Id, 1, (i + 1) * 100, 0, PriceMode.TaxExclusive)],
                    ImmediatePayment: new(bank, PaymentMethod.Bank)));
            await new BusinessExpenseService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                new(bank, ExpenseCategory.Other, i + 1, Day.AddDays(i), "Gün sınırı gideri"));
        }
        var now = DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
        var clock = new Clock(now);
        var report = await new DailyOverviewQuery(db, clock).ReadAsync();
        Assert.Equal(DateOnly.ParseExact(expectedDay, "yyyy-MM-dd", CultureInfo.InvariantCulture), report.Date);
        Assert.Equal(report.Today, report.Date); Assert.Equal("Europe/Istanbul", report.TimeZone);
        Assert.Equal(now, report.RequestedAtUtc); Assert.Equal(1, clock.Calls);
        var dayNumber = report.Date == Day ? 1 : 2;
        Assert.Equal(dayNumber * 100, report.SalesNetAmount);
        Assert.Equal(dayNumber * 100, report.CustomerCollectionAmount);
        Assert.Equal(dayNumber, report.MoneyOutAmount);
        var selectedDay = await new DailyOverviewQuery(db, new Clock(new(2026, 11, 1, 21, 0, 0, TimeSpan.Zero))).ReadAsync(Day);
        Assert.Equal(Day, selectedDay.Date); Assert.Equal(Day.AddDays(1), selectedDay.Today);
        Assert.Equal(100, selectedDay.SalesNetAmount); Assert.Equal(100, selectedDay.CustomerCollectionAmount);
    }

    [PostgresFact]
    public async Task Sale_split_payment_bulk_collection_product_return_and_cash_refund_belong_to_their_own_days()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = (await db.Parties.SingleAsync()).Id;
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var cash = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash);
        var opening = (await new PartyOpeningService(db, FixedClock()).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 100, Day.AddDays(-2), 0, "Devir")))!.Value.Entry;
        var product = new Product(Guid.NewGuid(), seed.TenantId, "DATED", "Tarihli hizmet", kind: ProductKind.Service);
        db.Products.Add(product); await db.SaveChangesAsync();
        async Task<Islek.Domain.Sales.Sale> Sell(decimal quantity) => (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Day, null, [new(product.Id, quantity, 60, 20, PriceMode.TaxInclusive)]))).Sale;
        var first = await Sell(2); var second = await Sell(1);
        var payments = new SalePaymentService(db);
        var cashKey = Guid.NewGuid();
        var cashInput = new ReceiveSalePayment(40, PaymentMethod.Cash, Day.AddDays(1), AccountId: cash);
        await payments.PostAsync(first.Id, cashKey, seed.UserId, cashInput);
        Assert.True((await payments.PostAsync(first.Id, cashKey, seed.UserId, cashInput)).Replayed);
        await payments.PostAsync(first.Id, Guid.NewGuid(), seed.UserId,
            new(20, PaymentMethod.Bank, Day.AddDays(1), AccountId: bank));
        var collectionKey = Guid.NewGuid();
        var collectionInput = new ReceiveCustomerCollection(bank, 90, PaymentMethod.Bank, Day.AddDays(2),
            [new(CollectionTarget.Sale, first.Id, 40), new(CollectionTarget.Sale, second.Id, 20),
             new(CollectionTarget.Opening, opening.Id, 30)]);
        var collections = new CustomerCollectionService(db);
        await collections.PostAsync(customer, collectionKey, seed.UserId, collectionInput);
        Assert.True((await collections.PostAsync(customer, collectionKey, seed.UserId,
            collectionInput with { Allocations = collectionInput.Allocations.Reverse().ToArray() }))!.Value.Replayed);
        await new SaleReturnService(db).PostAsync(first.Id, Guid.NewGuid(), seed.UserId,
            new(Day.AddDays(3), "Sonraki gün ürün iadesi", [new(first.Lines[0].Id, 1)]));
        var refundKey = Guid.NewGuid();
        var refundInput = new RecordSaleRefund(40, PaymentMethod.Bank, Day.AddDays(4), AccountId: bank);
        var refunds = new SaleRefundService(db);
        await refunds.PostAsync(first.Id, refundKey, seed.UserId, refundInput);
        Assert.True((await refunds.PostAsync(first.Id, refundKey, seed.UserId, refundInput)).Replayed);

        var expected = new (decimal Sales, decimal Returns, decimal Collected, decimal Refunded)[]
        {
            (150, 0, 0, 0), (0, 0, 60, 0), (0, 0, 90, 0), (0, 50, 0, 0), (0, 0, 0, 40), (0, 0, 0, 0)
        };
        decimal accountChange = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            var day = Day.AddDays(i);
            var report = await new DailyOverviewQuery(db, FixedClock()).ReadAsync(day);
            var row = expected[i];
            Assert.Equal(row.Sales, report.SalesNetAmount); Assert.Equal(row.Returns, report.ReturnsNetAmount);
            Assert.Equal(row.Sales - row.Returns, report.NetSalesAmount);
            Assert.Equal(row.Collected, report.CustomerCollectionAmount); Assert.Equal(row.Refunded, report.CustomerRefundAmount);
            Assert.Equal(row.Refunded, report.MoneyOutAmount);
            Assert.Equal(row.Collected, (await new DailyMoneyMovementQuery(db).ReadAsync(day, DailyMoneyDirection.Collections)).TotalAmount);
            Assert.Equal(row.Refunded, (await new DailyMoneyMovementQuery(db).ReadAsync(day, DailyMoneyDirection.Outflows)).TotalAmount);
            var sales = (await new SalesReportQuery(db).ReadAsync(day, day)).Totals;
            Assert.Equal(sales.NetSales, report.NetSalesAmount); Assert.Equal(sales.TotalIncludingTax, report.NetSalesIncludingTaxAmount);
            Assert.Equal(report.NetOperatingAccountChangeAmount, await db.AccountMovements
                .Where(x => x.OperationDate == day && x.Source != "Opening").SumAsync(x => (decimal?)x.Amount) ?? 0);
            accountChange += report.NetOperatingAccountChangeAmount;
        }
        Assert.Equal(110, accountChange);
        var split = await new DailyMoneyMovementQuery(db).ReadAsync(Day.AddDays(1), DailyMoneyDirection.Collections);
        Assert.Equal(2, split.TotalCount);
        Assert.Equal(new[] { PaymentMethod.Cash, PaymentMethod.Bank }, split.Entries.Select(x => x.Method!.Value).Order().ToArray());
        var bulk = await new DailyMoneyMovementQuery(db).ReadAsync(Day.AddDays(2), DailyMoneyDirection.Collections);
        Assert.Equal(collectionKey, Assert.Single(bulk.Entries).Id); Assert.Equal(90, bulk.TotalAmount);
        Assert.Equal(2, await db.SalePayments.CountAsync(x => x.CollectionId == collectionKey));
        Assert.Equal(3, await db.CollectionAllocations.CountAsync(x => x.CollectionId == collectionKey));
    }

    [PostgresFact]
    public async Task All_cards_share_a_snapshot_when_an_expense_commits_between_sales_and_payment_queries()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var injected = false;
        var interceptor = new BeforeCommand(async () =>
        {
            await using var writer = database.Context(seed.TenantId, admin: true);
            await new BusinessExpenseService(writer).PostAsync(Guid.NewGuid(), seed.UserId,
                new(bank, ExpenseCategory.Other, 5, Day, "Eşzamanlı gider"));
            injected = true;
        });
        await using var reader = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>()
            .UseNpgsql(database.AppConnectionString).AddInterceptors(interceptor).Options, new TestTenantContext(seed.TenantId));
        var report = await new DailyOverviewQuery(reader, FixedClock()).ReadAsync(Day);
        Assert.True(injected); Assert.Equal(0, report.BusinessExpenseAmount);
        await using var next = database.Context(seed.TenantId);
        Assert.Equal(5, (await new DailyOverviewQuery(next, FixedClock()).ReadAsync(Day)).BusinessExpenseAmount);
    }

    [PostgresFact]
    public async Task Movement_count_total_and_page_use_one_snapshot_when_a_new_expense_arrives()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var injected = false;
        var interceptor = new BeforeCommand(async () =>
        {
            await using var writer = database.Context(seed.TenantId, admin: true);
            await new BusinessExpenseService(writer).PostAsync(Guid.NewGuid(), seed.UserId,
                new(bank, ExpenseCategory.Other, 5, Day, "Liste okunurken eklenen gider"));
            injected = true;
        }, "ORDER BY");
        await using var reader = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>()
            .UseNpgsql(database.AppConnectionString).AddInterceptors(interceptor).Options, new TestTenantContext(seed.TenantId));
        var page = await new DailyMoneyMovementQuery(reader).ReadAsync(Day, DailyMoneyDirection.Outflows);
        Assert.True(injected); Assert.Equal(0, page.TotalCount); Assert.Equal(0, page.TotalAmount); Assert.Empty(page.Entries);
        var next = await new DailyMoneyMovementQuery(reader).ReadAsync(Day, DailyMoneyDirection.Outflows);
        Assert.Equal(5, next.TotalAmount); Assert.Single(next.Entries);
    }

    private sealed class BeforeCommand(Func<Task> write, string marker = "sale_payments") : DbCommandInterceptor
    {
        private bool _called;
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!_called && command.CommandText.Contains(marker, StringComparison.Ordinal))
            {
                _called = true;
                await write();
            }
            return result;
        }
    }

    [PostgresFact]
    public async Task Movement_api_requires_owner_exact_date_kind_and_valid_paging_and_disables_cache()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var path = $"/api/v1/tenants/{tenant}/reports/daily/movements";
        const string valid = "?date=2026-11-01&kind=Collections";
        using var noAuth = await anonymous.GetAsync(path + valid); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var denied = await employee.GetAsync(path + valid); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        foreach (var kind in new[] { "Collections", "Outflows" })
        {
            using var success = await owner.GetAsync(path + "?date=2026-11-01&kind=" + kind);
            await ApiHarness.StatusAsync(success, HttpStatusCode.OK); Assert.True(success.Headers.CacheControl!.NoStore);
            var data = await success.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(kind, data.GetProperty("kind").GetString()); Assert.Equal("2026-11-01", data.GetProperty("date").GetString());
            Assert.Equal(0, data.GetProperty("totalAmount").GetDecimal()); Assert.Empty(data.GetProperty("entries").EnumerateArray());
        }
        foreach (var query in new[] { "", "?kind=Collections", "?date=2026-11-01", valid + "&date=2026-11-01",
                     valid + "&kind=Outflows", valid + "&limit=0", valid + "&limit=101", valid + "&offset=-1",
                     "?date=&kind=Collections", "?date=01.11.2026&kind=Collections", "?date=2026-02-30&kind=Collections",
                     "?date=1999-12-31&kind=Collections", "?date=2101-01-01&kind=Outflows",
                     "?date=2026-11-01&kind=0", "?date=2026-11-01&kind=SupplierRefund" })
        {
            using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
            Assert.True(invalid.Headers.CacheControl!.NoStore);
        }
    }

    [PostgresFact]
    public async Task Api_validates_exact_single_dates_requires_owner_and_returns_uncached_contract()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner);
        var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        var path = $"/api/v1/tenants/{tenant}/reports/daily";
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        foreach (var date in new[] { "2000-01-01", "2100-12-31", "2028-02-29", "2026-11-01" })
        {
            using var response = await owner.GetAsync(path + "?date=" + date);
            await ApiHarness.StatusAsync(response, HttpStatusCode.OK);
            Assert.True(response.Headers.CacheControl!.NoStore);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(date, body.GetProperty("date").GetString());
            Assert.Equal("Europe/Istanbul", body.GetProperty("timeZone").GetString());
            foreach (var name in new[] { "salesNetAmount", "returnsNetAmount", "netSalesAmount", "customerCollectionAmount",
                         "customerRefundAmount", "supplierPaymentAmount", "businessExpenseAmount", "posCommissionAmount",
                         "supplierRefundAmount", "moneyOutAmount", "netOperatingAccountChangeAmount", "salesTaxAmount",
                         "returnsTaxAmount", "salesIncludingTaxAmount", "returnsIncludingTaxAmount", "netSalesIncludingTaxAmount" })
                Assert.Equal(0, body.GetProperty(name).GetDecimal());
        }
        foreach (var query in new[] { "?date", "?date=", "?date=%20", "?date=invalid", "?date=01.11.2026", "?date=2026-2-01",
                     "?date=2026-02-30", "?date=2026-02-29", "?date=1999-12-31", "?date=2101-01-01",
                     "?date=2026-11-01T00:00:00Z", "?date=2026-11-01&date=2026-11-01" })
        {
            using var invalid = await owner.GetAsync(path + query);
            await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
            Assert.Equal("application/problem+json", invalid.Content.Headers.ContentType!.MediaType);
        }
        using var defaultDay = await owner.GetAsync(path);
        await ApiHarness.StatusAsync(defaultDay, HttpStatusCode.OK);
        var current = await defaultDay.Content.ReadFromJsonAsync<JsonElement>();
        var expectedToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(
            current.GetProperty("requestedAtUtc").GetDateTimeOffset(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul")).DateTime);
        Assert.Equal(expectedToday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), current.GetProperty("today").GetString());
        Assert.Equal(current.GetProperty("today").GetString(), current.GetProperty("date").GetString());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await employee.GetAsync($"/api/v1/tenants/{other}/reports/daily");
        await ApiHarness.StatusAsync(foreign, HttpStatusCode.Forbidden);
    }
}
