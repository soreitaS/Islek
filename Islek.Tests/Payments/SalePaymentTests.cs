using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Sales;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Payments;

public sealed class SalePaymentTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Guid SaleId)> Sale()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 10, 120, 20, PriceMode.TaxInclusive)]));
        var sale = await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)]));
        return (seed, sale.Sale.Id);
    }
    [PostgresFact]
    public async Task Partial_then_full_payment_reduces_receivable_without_changing_stock_and_replay_is_safe()
    {
        var (seed, saleId) = await Sale(); await using var db = database.Context(seed.TenantId);
        var service = new SalePaymentService(db); var key = Guid.NewGuid(); var input = new ReceiveSalePayment(100, PaymentMethod.Cash, Date, "Peşinat", AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash));
        var first = await service.PostAsync(saleId, key, seed.UserId, input);
        Assert.False(first.Replayed); Assert.Equal("TH-2026-000001", first.Payment.Number);
        Assert.Equal(140, await db.PartyMovements.Where(x => x.SaleId != null || x.PaymentId != null).SumAsync(x => x.Amount));
        Assert.Equal(8, await db.StockMovements.SumAsync(x => x.Quantity));
        Assert.True((await service.PostAsync(saleId, key, seed.UserId, input with { Amount = 100.00m })).Replayed);
        await Assert.ThrowsAsync<PaymentConflictException>(() => service.PostAsync(saleId, key, seed.UserId, input with { Method = PaymentMethod.Bank }));
        await Assert.ThrowsAsync<PaymentExceedsRemainingException>(() => service.PostAsync(saleId, Guid.NewGuid(), seed.UserId, input with { Amount = 141 }));
        await service.PostAsync(saleId, Guid.NewGuid(), seed.UserId, input with { Amount = 140, Method = PaymentMethod.Card, AccountId = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Card) });
        Assert.Equal(0, await db.PartyMovements.Where(x => x.SaleId != null || x.PaymentId != null).SumAsync(x => x.Amount));
        Assert.True((await service.PostAsync(saleId, key, seed.UserId, input)).Replayed);
        Assert.Equal(2, await db.SalePayments.CountAsync()); Assert.Equal(2, await db.PaymentOutbox.CountAsync());
        db.ChangeTracker.Clear();
        var payment = await db.SalePayments.FirstAsync(); db.Remove(payment);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
    [PostgresFact]
    public async Task Concurrent_collections_cannot_exceed_debt_and_duplicate_commands_post_once()
    {
        var (seed, saleId) = await Sale();
        async Task<bool?> Post(Guid key, decimal amount)
        {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
                new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(seed.TenantId));
            try { return (await new SalePaymentService(db).PostAsync(saleId, key, seed.UserId, new(amount, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank)))).Replayed; }
            catch (PaymentExceedsRemainingException) { return null; }
        }
        var results = await Task.WhenAll(Post(Guid.NewGuid(), 200), Post(Guid.NewGuid(), 200));
        Assert.Single(results, x => x.HasValue); Assert.Single(results, x => !x.HasValue);
        var key = Guid.NewGuid(); var same = await Task.WhenAll(Post(key, 40), Post(key, 40));
        Assert.Single(same, x => x == true); Assert.Single(same, x => x == false);
        await using var check = database.Context(seed.TenantId);
        Assert.Equal(240, await check.SalePayments.SumAsync(x => x.Amount)); Assert.Equal(2, await check.PaymentOutbox.CountAsync());
        Assert.Equal(8, await check.StockMovements.SumAsync(x => x.Quantity));
    }
    [PostgresFact]
    public async Task Failure_in_outbox_rolls_back_payment_and_debt_and_key_can_retry()
    {
        var (seed, saleId) = await Sale(); var key = Guid.NewGuid();
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_payment() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_payment BEFORE INSERT ON islek.payment_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_payment();
            """);
        try
        {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SalePaymentService(db).PostAsync(saleId, key, seed.UserId, new(100, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
            await using var check = database.Context(seed.TenantId);
            Assert.Empty(await check.SalePayments.ToArrayAsync()); Assert.Empty(await check.PaymentOutbox.ToArrayAsync());
            Assert.Empty(await check.PartyMovements.Where(x => x.PaymentId != null).ToArrayAsync());
            Assert.Equal(240, await check.PartyMovements.Where(x => x.SaleId != null).SumAsync(x => x.Amount));
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_payment ON islek.payment_outbox; DROP FUNCTION islek.fail_payment();"); }
        await using var retry = database.Context(seed.TenantId);
        Assert.Equal(1, (await new SalePaymentService(retry).PostAsync(saleId, key, seed.UserId, new(100, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)))).Payment.Sequence);
    }
    [PostgresFact]
    public async Task Invalid_amount_dates_and_foreign_sales_are_rejected_and_rls_cannot_be_bypassed()
    {
        var (seed, saleId) = await Sale(); var other = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId); var service = new SalePaymentService(db);
        foreach (var amount in new[] { 0m, -1m, 0.001m })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(saleId, Guid.NewGuid(), seed.UserId, new(amount, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(saleId, Guid.NewGuid(), seed.UserId, new(10, PaymentMethod.Cash, Date.AddDays(-1), AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
        await service.PostAsync(saleId, Guid.NewGuid(), seed.UserId, new(10, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank)));
        await using var foreign = database.Context(other.TenantId);
        await Assert.ThrowsAsync<PaymentSaleNotFoundException>(() => new SalePaymentService(foreign).PostAsync(saleId, Guid.NewGuid(), other.UserId, new(10, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))));
        Assert.Empty(await foreign.SalePayments.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await foreign.PaymentOutbox.IgnoreQueryFilters().ToArrayAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.sale_payments")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }
}
