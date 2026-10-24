using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Refunds;

public sealed class SaleRefundTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Sale Sale)> Seed(bool returned = true, bool paid = true, decimal quantity = 2)
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 10, 120, 20, PriceMode.TaxInclusive)]));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)]))).Sale;
        if (paid) await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(240, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)));
        if (returned) await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "İade", [new(Assert.Single(sale.Lines).Id, quantity)]));
        return (seed, sale);
    }
    private IslekDbContext ConcurrentContext(Guid tenant) => new(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
        new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(tenant));

    [PostgresFact]
    public async Task Partial_then_full_refund_closes_credit_updates_statement_preserves_stock_and_replays_safely()
    {
        var (seed, sale) = await Seed(); await using var db = database.Context(seed.TenantId);
        var service = new SaleRefundService(db); var key = Guid.NewGuid(); var input = new RecordSaleRefund(100, PaymentMethod.Bank, Date, "İlk geri ödeme", AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank));
        var first = await service.PostAsync(sale.Id, key, seed.UserId, input);
        Assert.False(first.Replayed); Assert.Equal("PO-2026-000001", first.Refund.Number);
        var totals = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync();
        Assert.Equal(100, totals.RefundedAmount); Assert.Equal(140, totals.RefundDueAmount); Assert.Equal(0, totals.RemainingAmount); Assert.Equal(240, totals.PaidAmount); Assert.Equal(140, totals.NetPaidAmount);
        Assert.Equal(-140, await db.PartyMovements.Where(x => x.ReceiptId == null).SumAsync(x => x.Amount));
        Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(1000, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.True((await service.PostAsync(sale.Id, key, seed.UserId, input with { Amount = 100.00m })).Replayed);
        await Assert.ThrowsAsync<RefundConflictException>(() => service.PostAsync(sale.Id, key, seed.UserId, input with { Method = PaymentMethod.Card }));
        await Assert.ThrowsAsync<RefundExceedsDueException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Amount = 140.01m }));
        await service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Amount = 140, Method = PaymentMethod.Card, AccountId = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card) });
        totals = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync();
        Assert.Equal(0, totals.RefundDueAmount); Assert.Equal(0, totals.RemainingAmount); Assert.Equal(0, totals.NetPaidAmount);
        Assert.Equal(0, await db.PartyMovements.Where(x => x.ReceiptId == null).SumAsync(x => x.Amount));
        Assert.True((await service.PostAsync(sale.Id, key, seed.UserId, input)).Replayed);
        await Assert.ThrowsAsync<PaymentExceedsRemainingException>(() => new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(1, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
        var statement = (await new PartyStatementQuery(db).ReadAsync(sale.CustomerId))!;
        Assert.Equal(2, statement.Entries.Count(x => x.Type == StatementEntryType.SaleRefund));
        Assert.All(statement.Entries.Where(x => x.Type == StatementEntryType.SaleRefund), x => { Assert.True(x.Debit > 0); Assert.Equal(sale.Number, x.RelatedSaleNumber); Assert.NotNull(x.PaymentMethod); });
        Assert.Equal(2, await db.RefundOutbox.CountAsync()); Assert.Equal(2, await db.SaleRefunds.CountAsync());
        db.ChangeTracker.Clear(); var refund = await db.SaleRefunds.FirstAsync(); db.Remove(refund);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Unpaid_return_and_paid_sale_without_return_cannot_be_refunded()
    {
        var (seed, sale) = await Seed(returned: false); await using var db = database.Context(seed.TenantId);
        await Assert.ThrowsAsync<RefundExceedsDueException>(() => new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(1, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
        var (unpaid, returned) = await Seed(paid: false); await using var unpaidDb = database.Context(unpaid.TenantId);
        await Assert.ThrowsAsync<RefundExceedsDueException>(() => new SaleRefundService(unpaidDb).PostAsync(returned.Id, Guid.NewGuid(), unpaid.UserId, new(1, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
        Assert.Empty(await unpaidDb.SaleRefunds.ToListAsync());
    }

    [PostgresFact]
    public async Task Subsequent_product_return_creates_only_the_additional_credit_after_prior_refund()
    {
        var (seed, sale) = await Seed(quantity: 1); await using var db = database.Context(seed.TenantId);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(120, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)));
        var settled = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync();
        Assert.Equal(120, settled.NetPaidAmount); Assert.Equal(120, settled.AdjustedTotalAmount); Assert.Equal(0, settled.RefundDueAmount); Assert.Equal(0, settled.RemainingAmount);
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kalan ürün", [new(Assert.Single(sale.Lines).Id, 1)]));
        var totals = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync(); Assert.Equal(120, totals.RefundDueAmount);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(120, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank)));
        Assert.Equal(0, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).RefundDueAmount);
    }

    [PostgresFact]
    public async Task Concurrent_refunds_cannot_overpay_and_duplicate_commands_post_once()
    {
        var (seed, sale) = await Seed();
        async Task<bool?> Post(Guid key, decimal amount)
        {
            await using var db = ConcurrentContext(seed.TenantId);
            try { return (await new SaleRefundService(db).PostAsync(sale.Id, key, seed.UserId, new(amount, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)))).Replayed; }
            catch (RefundExceedsDueException) { return null; }
        }
        var results = await Task.WhenAll(Post(Guid.NewGuid(), 200), Post(Guid.NewGuid(), 200));
        Assert.Single(results, x => x.HasValue); Assert.Single(results, x => !x.HasValue);
        var key = Guid.NewGuid(); var same = await Task.WhenAll(Post(key, 40), Post(key, 40));
        Assert.Single(same, x => x == true); Assert.Single(same, x => x == false);
        await using var check = database.Context(seed.TenantId);
        Assert.Equal(240, await check.SaleRefunds.SumAsync(x => x.Amount)); Assert.Equal(2, await check.RefundOutbox.CountAsync());
    }

    [PostgresFact]
    public async Task Outbox_failure_rolls_back_refund_and_debt_then_same_key_can_retry()
    {
        var (seed, sale) = await Seed(); var key = Guid.NewGuid(); var input = new RecordSaleRefund(100, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash));
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_refund() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_refund BEFORE INSERT ON islek.refund_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_refund();
            """);
        try
        {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SaleRefundService(db).PostAsync(sale.Id, key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId);
            Assert.Empty(await check.SaleRefunds.ToArrayAsync()); Assert.Empty(await check.RefundOutbox.ToArrayAsync());
            Assert.Empty(await check.PartyMovements.Where(x => x.RefundId != null).ToArrayAsync());
            Assert.Equal(240, (await SaleSettlementQuery.Read(check, [sale.Id]).SingleAsync()).RefundDueAmount);
            Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_refund ON islek.refund_outbox; DROP FUNCTION islek.fail_refund();"); }
        await using var retry = database.Context(seed.TenantId);
        Assert.Equal(1, (await new SaleRefundService(retry).PostAsync(sale.Id, key, seed.UserId, input)).Refund.Sequence);
    }

    [PostgresFact]
    public async Task Source_dates_input_precision_and_tenant_boundaries_are_enforced()
    {
        var (seed, sale) = await Seed(returned: false); var other = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date.AddDays(1), "Ertesi gün", [new(Assert.Single(sale.Lines).Id, 2)]));
        var service = new SaleRefundService(db); var input = new RecordSaleRefund(10, PaymentMethod.Cash, Date.AddDays(1), AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash));
        foreach (var amount in new[] { 0m, -1m, 0.001m })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Amount = amount }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = Date }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = new(2101, 1, 1) }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Method = (PaymentMethod)999 }));
        await service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input);
        await using var foreign = database.Context(other.TenantId);
        await Assert.ThrowsAsync<RefundSaleNotFoundException>(() => new SaleRefundService(foreign).PostAsync(sale.Id, Guid.NewGuid(), other.UserId, input));
        Assert.Empty(await foreign.SaleRefunds.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await foreign.RefundOutbox.IgnoreQueryFilters().ToArrayAsync());
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.SaleRefunds.IgnoreQueryFilters().ToArrayAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.sale_refunds")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }
}
