using Islek.Domain.Payments;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Sales;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Purchasing;

public sealed class SupplierPaymentTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, GoodsReceipt Receipt)> Seed()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        var result = await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId,
            new(party, Date, null, [new(seed.ProductId, 10, 120, 20, PriceMode.TaxInclusive)]));
        return (seed, result.Receipt);
    }
    [PostgresFact]
    public async Task Partial_then_full_payment_closes_supplier_debt_preserves_stock_and_replays_once()
    {
        var (seed, receipt) = await Seed(); await using var db = database.Context(seed.TenantId);
        var service = new SupplierPaymentService(db); var key = Guid.NewGuid(); var input = new RecordSupplierPayment(500, PaymentMethod.Bank, Date, "İlk ödeme", AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank, true));
        var first = await service.PostAsync(receipt.Id, key, seed.UserId, input);
        Assert.False(first.Replayed); Assert.Equal("TO-2026-000001", first.Payment.Number);
        var settlement = await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync(); Assert.Equal(500, settlement.PaidAmount); Assert.Equal(700, settlement.RemainingAmount);
        Assert.Equal(-700, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(1000, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.True((await service.PostAsync(receipt.Id, key, seed.UserId, input with { Amount = 500.00m })).Replayed);
        await Assert.ThrowsAsync<SupplierPaymentConflictException>(() => service.PostAsync(receipt.Id, key, seed.UserId, input with { Method = PaymentMethod.Cash }));
        await Assert.ThrowsAsync<SupplierPaymentExceedsRemainingException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Amount = 700.01m }));
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Amount = 700, Method = PaymentMethod.Card });
        Assert.Equal(0, (await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync()).RemainingAmount);
        Assert.Equal(0, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Equal(1, await db.StockMovements.CountAsync());
        Assert.True((await service.PostAsync(receipt.Id, key, seed.UserId, input)).Replayed);
        Assert.Equal(2, await db.SupplierPayments.CountAsync()); Assert.Equal(2, await db.SupplierPaymentOutbox.CountAsync());
        var statement = (await new PartyStatementQuery(db).ReadAsync(receipt.SupplierId))!;
        Assert.Equal(0, statement.ClosingBalance);
        Assert.All(statement.Entries.Where(x => x.Type == StatementEntryType.SupplierPayment), x => { Assert.True(x.Debit > 0); Assert.Equal(receipt.Number, x.RelatedReceiptNumber); Assert.Null(x.RelatedSaleNumber); Assert.NotNull(x.PaymentMethod); });
        Assert.Equal(2, statement.Entries.Count(x => x.Type == StatementEntryType.SupplierPayment));
        var filtered = (await new PartyStatementQuery(db).ReadAsync(receipt.SupplierId, Date.AddDays(1)))!; Assert.Equal(0, filtered.OpeningBalance); Assert.Empty(filtered.Entries);
        db.ChangeTracker.Clear(); var payment = await db.SupplierPayments.FirstAsync(); db.Remove(payment);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
    [PostgresFact]
    public async Task Concurrent_payments_cannot_exceed_receipt_debt_and_identical_commands_post_once()
    {
        var (seed, receipt) = await Seed();
        async Task<bool?> Post(Guid key, decimal amount)
        {
            await using var db = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
                new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(seed.TenantId));
            try { return (await new SupplierPaymentService(db).PostAsync(receipt.Id, key, seed.UserId, new(amount, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank, true)))).Replayed; }
            catch (SupplierPaymentExceedsRemainingException) { return null; }
        }
        var results = await Task.WhenAll(Post(Guid.NewGuid(), 1000), Post(Guid.NewGuid(), 1000));
        Assert.Single(results, x => x.HasValue); Assert.Single(results, x => !x.HasValue);
        var key = Guid.NewGuid(); var same = await Task.WhenAll(Post(key, 200), Post(key, 200));
        Assert.Single(same, x => x == true); Assert.Single(same, x => x == false);
        await using var check = database.Context(seed.TenantId);
        Assert.Equal(1200, await check.SupplierPayments.SumAsync(x => x.Amount)); Assert.Equal(2, await check.SupplierPaymentOutbox.CountAsync());
        Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
    }
    [PostgresFact]
    public async Task Failure_in_outbox_rolls_back_document_and_debt_then_same_key_can_retry()
    {
        var (seed, receipt) = await Seed(); var key = Guid.NewGuid(); var input = new RecordSupplierPayment(500, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash, true));
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_supplier_payment() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_supplier_payment BEFORE INSERT ON islek.supplier_payment_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_supplier_payment();
            """);
        try
        {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SupplierPaymentService(db).PostAsync(receipt.Id, key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId);
            Assert.Empty(await check.SupplierPayments.ToArrayAsync()); Assert.Empty(await check.SupplierPaymentOutbox.ToArrayAsync());
            Assert.Empty(await check.PartyMovements.Where(x => x.SupplierPaymentId != null).ToArrayAsync());
            Assert.Equal(1200, (await ReceiptSettlementQuery.Read(check, [receipt.Id]).SingleAsync()).RemainingAmount);
            Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_supplier_payment ON islek.supplier_payment_outbox; DROP FUNCTION islek.fail_supplier_payment();"); }
        await using var retry = database.Context(seed.TenantId);
        Assert.Equal(1, (await new SupplierPaymentService(retry).PostAsync(receipt.Id, key, seed.UserId, input)).Payment.Sequence);
    }
    [PostgresFact]
    public async Task Invalid_amount_dates_and_foreign_receipts_are_rejected_and_rls_cannot_be_bypassed()
    {
        var (seed, receipt) = await Seed(); var other = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var service = new SupplierPaymentService(db); var input = new RecordSupplierPayment(10, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash, true));
        foreach (var amount in new[] { 0m, -1m, 0.001m })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Amount = amount }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = Date.AddDays(-1) }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = new(2101, 1, 1) }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input with { Method = (PaymentMethod)999 }));
        await service.PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, input);
        await using var foreign = database.Context(other.TenantId);
        await Assert.ThrowsAsync<SupplierPaymentReceiptNotFoundException>(() => new SupplierPaymentService(foreign).PostAsync(receipt.Id, Guid.NewGuid(), other.UserId, input));
        Assert.Empty(await foreign.SupplierPayments.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await foreign.SupplierPaymentOutbox.IgnoreQueryFilters().ToArrayAsync());
        await using var noTenant = database.Context(null); Assert.Empty(await noTenant.SupplierPayments.IgnoreQueryFilters().ToArrayAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.supplier_payments")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }
    [PostgresFact]
    public async Task Payment_is_limited_to_its_receipt_and_does_not_offset_customer_receivables()
    {
        var (seed, receipt) = await Seed(); await using var db = database.Context(seed.TenantId);
        var second = (await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(receipt.SupplierId, Date, null, [new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive)]))).Receipt;
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(receipt.SupplierId, Date, null, [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)]))).Sale;
        await Assert.ThrowsAsync<SupplierPaymentExceedsRemainingException>(() => new SupplierPaymentService(db).PostAsync(second.Id, Guid.NewGuid(), seed.UserId, new(121, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash, true))));
        await new SupplierPaymentService(db).PostAsync(receipt.Id, Guid.NewGuid(), seed.UserId, new(500, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash, true)));
        Assert.Equal(700, (await ReceiptSettlementQuery.Read(db, [receipt.Id]).SingleAsync()).RemainingAmount);
        Assert.Equal(120, (await ReceiptSettlementQuery.Read(db, [second.Id]).SingleAsync()).RemainingAmount);
        Assert.Equal(240, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).RemainingAmount);
        Assert.Equal(-820, await db.PartyMovements.Where(x => x.ReceiptId != null || x.SupplierPaymentId != null).SumAsync(x => x.Amount));
        var key = (await db.SupplierPayments.SingleAsync()).Id;
        await Assert.ThrowsAsync<SupplierPaymentConflictException>(() => new SupplierPaymentService(db).PostAsync(second.Id, key, seed.UserId, new(500, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash, true))));
    }
}
