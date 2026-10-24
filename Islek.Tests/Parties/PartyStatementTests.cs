using Islek.Domain.Sales;
using Islek.Domain.Payments;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Payments;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Parties;

public sealed class PartyStatementTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly First = new(2026, 10, 18);
    private async Task<(SeededTenant Seed, Guid Party, Guid Sale)> History()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        // Intentionally post a purchase with a later business date first.
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, First.AddDays(2), "IRS-1", [new(seed.ProductId, 10, 100, 20, PriceMode.TaxExclusive)]));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, First, "Tezgah", [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)]))).Sale;
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(100, PaymentMethod.Cash, First.AddDays(1), "İlk ödeme", AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)));
        return (seed, party, sale.Id);
    }
    [PostgresFact]
    public async Task Full_history_orders_by_business_date_and_reconciles_signed_movements_without_costs()
    {
        var (seed, party, _) = await History(); await using var db = database.Context(seed.TenantId);
        var statement = (await new PartyStatementQuery(db).ReadAsync(party))!;
        Assert.Equal(3, statement.TotalCount); Assert.Equal(0, statement.OpeningBalance);
        Assert.Equal(240, statement.DebitTotal); Assert.Equal(1300, statement.CreditTotal); Assert.Equal(-1060, statement.ClosingBalance);
        Assert.Equal(new[] { StatementEntryType.Sale, StatementEntryType.Payment, StatementEntryType.GoodsReceipt }, statement.Entries.Select(x => x.Type));
        Assert.Equal(new[] { 240m, 140m, -1060m }, statement.Entries.Select(x => x.Balance));
        Assert.Equal(statement.ClosingBalance, await db.PartyMovements.SumAsync(x => x.Amount));
        Assert.Equal("ST-2026-000001", statement.Entries[1].RelatedSaleNumber); Assert.Equal(PaymentMethod.Cash, statement.Entries[1].PaymentMethod);
        Assert.Equal("İlk ödeme", statement.Entries[1].Reference); Assert.Equal(8, await db.StockMovements.SumAsync(x => x.Quantity));
    }
    [PostgresFact]
    public async Task Inclusive_date_filter_carries_opening_and_empty_period_retains_it()
    {
        var (seed, party, _) = await History(); await using var db = database.Context(seed.TenantId);
        var query = new PartyStatementQuery(db);
        var paymentDay = (await query.ReadAsync(party, First.AddDays(1), First.AddDays(1)))!;
        Assert.Equal(240, paymentDay.OpeningBalance); Assert.Equal(0, paymentDay.DebitTotal); Assert.Equal(100, paymentDay.CreditTotal);
        Assert.Equal(140, paymentDay.ClosingBalance); Assert.Single(paymentDay.Entries);
        var later = (await query.ReadAsync(party, First.AddDays(10), First.AddDays(11)))!;
        Assert.Empty(later.Entries); Assert.Equal(-1060, later.OpeningBalance); Assert.Equal(later.OpeningBalance, later.ClosingBalance);
        var earlier = (await query.ReadAsync(party, to: First.AddDays(-1)))!; Assert.Empty(earlier.Entries); Assert.Equal(0, earlier.ClosingBalance);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(party, First.AddDays(1), First));
    }
    [PostgresFact]
    public async Task Pagination_keeps_period_totals_and_carries_the_balance_across_pages()
    {
        var (seed, party, _) = await History(); await using var db = database.Context(seed.TenantId);
        var query = new PartyStatementQuery(db);
        var a = (await query.ReadAsync(party, limit: 2))!; var b = (await query.ReadAsync(party, offset: 2, limit: 2))!;
        Assert.True(a.HasMore); Assert.False(b.HasMore); Assert.Equal(3, b.TotalCount); Assert.Single(b.Entries);
        Assert.Equal(140, b.PageOpeningBalance); Assert.Equal(a.ClosingBalance, b.ClosingBalance);
        Assert.Equal(3, a.Entries.Concat(b.Entries).Select(x => x.MovementId).Distinct().Count());
        var beyond = (await query.ReadAsync(party, offset: 100))!;
        Assert.Empty(beyond.Entries); Assert.False(beyond.HasMore); Assert.Equal(-1060, beyond.PageOpeningBalance);
    }
    [PostgresFact]
    public async Task More_than_one_hundred_movements_are_not_truncated_and_equal_timestamps_have_stable_pages()
    {
        var (seed, party, sale) = await History(); await using var db = database.Context(seed.TenantId);
        for (var i = 0; i < 101; i++)
            await new SalePaymentService(db).PostAsync(sale, Guid.NewGuid(), seed.UserId, new(1, PaymentMethod.Bank, First.AddDays(1), AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank)));
        await using (var admin = database.Context(seed.TenantId, admin: true))
            await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.party_movements SET created_at_utc = TIMESTAMPTZ '2026-10-19 10:00:00+00' WHERE tenant_id = {seed.TenantId}");
        var query = new PartyStatementQuery(db); var all = new List<Guid>();
        for (var offset = 0; offset < 104; offset += 50)
        {
            var page = (await query.ReadAsync(party, offset: offset, limit: 50))!;
            Assert.Equal(104, page.TotalCount); Assert.Equal(-1161, page.ClosingBalance);
            all.AddRange(page.Entries.Select(x => x.MovementId));
            var again = (await query.ReadAsync(party, offset: offset, limit: 50))!;
            Assert.Equal(page.Entries.Select(x => x.MovementId), again.Entries.Select(x => x.MovementId));
        }
        Assert.Equal(104, all.Distinct().Count());
    }
    [PostgresFact]
    public async Task Empty_existing_party_has_zero_statement_and_cross_tenant_party_is_not_found()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); var other = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId); var party = (await db.Parties.SingleAsync()).Id;
        var statement = (await new PartyStatementQuery(db).ReadAsync(party))!;
        Assert.Empty(statement.Entries); Assert.Equal(0, statement.TotalCount); Assert.Equal(0, statement.ClosingBalance);
        await using var foreign = database.Context(other.TenantId);
        Assert.Null(await new PartyStatementQuery(foreign).ReadAsync(party));
        Assert.Null(await new PartyStatementQuery(db).ReadAsync(Guid.NewGuid()));
    }
}
