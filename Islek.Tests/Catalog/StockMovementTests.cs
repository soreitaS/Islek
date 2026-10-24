using Islek.Domain.Catalog;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class StockMovementTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly First = new(2026, 10, 18);
    private async Task<(SeededTenant Seed, Guid Party)> History()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        var receipt = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, First, "IRS-1",
            [new(seed.ProductId, 5, 100, 20, PriceMode.TaxExclusive), new(seed.ProductId, 5, 120, 20, PriceMode.TaxInclusive)]))).Receipt;
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, First.AddDays(1), "Tezgah",
            [new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive), new(seed.ProductId, 1, 240, 20, PriceMode.TaxInclusive)]))).Sale;
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(100, PaymentMethod.Cash, First.AddDays(1), AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)));
        await new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(500, PaymentMethod.Bank, First.AddDays(1), AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank, true)));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(First.AddDays(2), "Ambalaj hasarı", [new(sale.Lines[0].Id, 1)]));
        return (seed, party);
    }
    [PostgresFact]
    public async Task Receipt_sale_and_return_lines_reconcile_stock_without_payment_movements()
    {
        var (seed, party) = await History(); await using var db = database.Context(seed.TenantId);
        var result = (await new StockMovementQuery(db).ReadAsync(seed.ProductId))!;
        Assert.Equal(5, result.TotalCount); Assert.Equal(0, result.OpeningQuantity); Assert.Equal(11, result.IncomingTotal);
        Assert.Equal(2, result.OutgoingTotal); Assert.Equal(9, result.ClosingQuantity); Assert.Equal(9, result.CurrentQuantity);
        Assert.Equal(2, result.Entries.Count(x => x.Type == StockEntryType.GoodsReceipt)); Assert.Equal(2, result.Entries.Count(x => x.Type == StockEntryType.Sale));
        var returned = Assert.Single(result.Entries, x => x.Type == StockEntryType.SaleReturn);
        Assert.Equal("ST-2026-000001", returned.RelatedSaleNumber); Assert.Equal("Ambalaj hasarı", returned.Reference);
        Assert.All(result.Entries, x => { Assert.Equal(party, x.PartyId); Assert.Equal("Pilot cari", x.PartyName); Assert.Equal(x.Quantity, x.Incoming - x.Outgoing); });
        Assert.Equal(5, result.Entries.Select(x => x.DocumentLineId).Distinct().Count());
        var balance = result.OpeningQuantity;
        foreach (var entry in result.Entries) Assert.Equal(balance += entry.Quantity, entry.Balance);
        Assert.Equal(await db.StockMovements.SumAsync(x => x.Quantity), result.ClosingQuantity);
        Assert.Equal(5, await db.StockMovements.CountAsync());
    }
    [PostgresFact]
    public async Task Inclusive_dates_carry_opening_and_distinguish_period_end_from_current_stock()
    {
        var (seed, _) = await History(); await using var db = database.Context(seed.TenantId); var query = new StockMovementQuery(db);
        var saleDay = (await query.ReadAsync(seed.ProductId, First.AddDays(1), First.AddDays(1)))!;
        Assert.Equal(10, saleDay.OpeningQuantity); Assert.Equal(0, saleDay.IncomingTotal); Assert.Equal(2, saleDay.OutgoingTotal);
        Assert.Equal(8, saleDay.ClosingQuantity); Assert.Equal(9, saleDay.CurrentQuantity); Assert.Equal(2, saleDay.Entries.Count);
        var returnDay = (await query.ReadAsync(seed.ProductId, First.AddDays(2), First.AddDays(2)))!;
        Assert.Equal(8, returnDay.OpeningQuantity); Assert.Equal(1, returnDay.IncomingTotal); Assert.Equal(9, returnDay.ClosingQuantity); Assert.Single(returnDay.Entries);
        var after = (await query.ReadAsync(seed.ProductId, First.AddDays(10), First.AddDays(11)))!;
        Assert.Empty(after.Entries); Assert.Equal(9, after.OpeningQuantity); Assert.Equal(9, after.ClosingQuantity);
        var before = (await query.ReadAsync(seed.ProductId, to: First.AddDays(-1)))!;
        Assert.Empty(before.Entries); Assert.Equal(0, before.ClosingQuantity); Assert.Equal(9, before.CurrentQuantity);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(seed.ProductId, First.AddDays(1), First));
    }
    [PostgresFact]
    public async Task More_than_one_hundred_lines_have_stable_pages_and_carry_stock_across_pages()
    {
        var (seed, party) = await History(); await using var db = database.Context(seed.TenantId);
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, First.AddDays(3), null,
            Enumerable.Range(0, 100).Select(_ => new Islek.Domain.Purchasing.ReceiptLineInput(seed.ProductId, 1, 1, 0, PriceMode.TaxExclusive)).ToArray()));
        await using (var admin = database.Context(seed.TenantId, admin: true))
            await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.stock_movements SET created_at_utc = TIMESTAMPTZ '2026-10-19 10:00:00+00' WHERE tenant_id = {seed.TenantId}");
        var query = new StockMovementQuery(db); var ids = new List<Guid>(); var lastBalance = 0m;
        for (var offset = 0; offset < 105; offset += 50)
        {
            var page = (await query.ReadAsync(seed.ProductId, offset: offset))!;
            Assert.Equal(105, page.TotalCount); Assert.Equal(109, page.ClosingQuantity); Assert.Equal(111, page.IncomingTotal); Assert.Equal(2, page.OutgoingTotal);
            Assert.Equal(lastBalance, page.PageOpeningQuantity); lastBalance = page.Entries[^1].Balance;
            Assert.Equal(offset < 100, page.HasMore); ids.AddRange(page.Entries.Select(x => x.MovementId));
            var again = (await query.ReadAsync(seed.ProductId, offset: offset))!;
            Assert.Equal(page.Entries.Select(x => x.MovementId), again.Entries.Select(x => x.MovementId));
        }
        Assert.Equal(105, ids.Distinct().Count()); Assert.Equal(109, lastBalance);
        var beyond = (await query.ReadAsync(seed.ProductId, offset: int.MaxValue))!;
        Assert.Empty(beyond.Entries); Assert.False(beyond.HasMore); Assert.Equal(109, beyond.PageOpeningQuantity);
    }
    [PostgresFact]
    public async Task Backdated_documents_are_ordered_by_operation_date_and_current_stock_remains_correct()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId); var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, First.AddDays(2), null, [new(seed.ProductId, 10, 100, 0, PriceMode.TaxExclusive)]));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, First, null, [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)]))).Sale;
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(First.AddDays(1), "İade", [new(Assert.Single(sale.Lines).Id, 1)]));
        var result = (await new StockMovementQuery(db).ReadAsync(seed.ProductId))!;
        Assert.Equal(new[] { StockEntryType.Sale, StockEntryType.SaleReturn, StockEntryType.GoodsReceipt }, result.Entries.Select(x => x.Type));
        Assert.Equal(new[] { -2m, -1m, 9m }, result.Entries.Select(x => x.Balance)); Assert.Equal(9, result.CurrentQuantity);
    }
    [PostgresFact]
    public async Task Empty_product_has_zero_history_services_and_foreign_products_are_not_readable()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); var other = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service); db.Products.Add(service); await db.SaveChangesAsync();
        var query = new StockMovementQuery(db); var empty = (await query.ReadAsync(seed.ProductId))!;
        Assert.Empty(empty.Entries); Assert.Equal(0, empty.TotalCount); Assert.Equal(0, empty.OpeningQuantity); Assert.Equal(0, empty.ClosingQuantity); Assert.Equal(0, empty.CurrentQuantity);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(service.Id));
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(seed.ProductId, limit: 101));
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(seed.ProductId, offset: -1));
        await using var foreign = database.Context(other.TenantId); Assert.Null(await new StockMovementQuery(foreign).ReadAsync(seed.ProductId));
        await using var noTenant = database.Context(null); Assert.Null(await new StockMovementQuery(noTenant).ReadAsync(seed.ProductId));
        Assert.Null(await query.ReadAsync(Guid.NewGuid()));
    }
}
