using Islek.Domain.Payments;
using Islek.Domain.Returns;
using Islek.Domain.Sales;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Returns;

public sealed class SaleReturnTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Sale Sale)> Seed(bool twoLines = false)
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 10, 120, 20, PriceMode.TaxInclusive)]));
        var lines = twoLines ? new SaleLineInput[] { new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive), new(seed.ProductId, 1, 240, 20, PriceMode.TaxInclusive) }
            : [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)];
        var result = await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, lines));
        return (seed, result.Sale);
    }
    private IslekDbContext ConcurrentContext(Guid tenant) => new(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
        new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(tenant));

    [PostgresFact]
    public async Task Partial_and_full_returns_restore_original_cost_reduce_debt_show_in_statement_and_replay_once()
    {
        var (seed, sale) = await Seed(); var line = Assert.Single(sale.Lines);
        await using var db = database.Context(seed.TenantId);
        // Current average cost changes; the return must use the original sale cost (100).
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(sale.CustomerId, Date, null, [new(seed.ProductId, 2, 240, 20, PriceMode.TaxInclusive)]));
        var key = Guid.NewGuid(); var input = new PostSaleReturn(Date, "Ambalaj hasarlı", [new(line.Id, 1)]); var service = new SaleReturnService(db);
        var first = await service.PostAsync(sale.Id, key, seed.UserId, input);
        Assert.False(first.Replayed); Assert.Equal("IA-2026-000001", first.Return.Number); Assert.Equal(120, first.Return.TotalAmount);
        Assert.Equal(100, Assert.Single(first.Return.Lines).NetCost);
        Assert.Equal(11, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(1300, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.Equal(120, await db.PartyMovements.Where(x => x.ReceiptId == null).SumAsync(x => x.Amount));
        Assert.True((await service.PostAsync(sale.Id, key, seed.UserId, input with { Lines = [new(line.Id, 1.0000m)] })).Replayed);
        await Assert.ThrowsAsync<ReturnConflictException>(() => service.PostAsync(sale.Id, key, seed.UserId, input with { Reason = "Farklı" }));
        await Assert.ThrowsAsync<ReturnExceedsQuantityException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(line.Id, 1.0001m)] }));
        await service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input);
        Assert.True((await service.PostAsync(sale.Id, key, seed.UserId, input)).Replayed);
        Assert.Equal(12, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(1400, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.Equal(0, (await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync()).RemainingAmount);
        Assert.Equal(2, await db.ReturnOutbox.CountAsync()); Assert.Equal(2, await db.PartyMovements.CountAsync(x => x.ReturnId != null));
        var statement = (await new PartyStatementQuery(db).ReadAsync(sale.CustomerId))!;
        Assert.Equal(2, statement.Entries.Count(x => x.Type == StatementEntryType.SaleReturn));
        Assert.All(statement.Entries.Where(x => x.Type == StatementEntryType.SaleReturn), x => { Assert.Equal(-120, x.Amount); Assert.Equal(sale.Number, x.RelatedSaleNumber); Assert.Null(x.PaymentMethod); });
        db.ChangeTracker.Clear(); var document = await db.SaleReturns.FirstAsync(); db.Remove(document);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Paid_sale_return_creates_refund_due_and_return_reduces_limit_on_new_collections()
    {
        var (seed, sale) = await Seed(); var line = Assert.Single(sale.Lines); await using var db = database.Context(seed.TenantId);
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(100, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash)));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kısmi", [new(line.Id, 1)]));
        await Assert.ThrowsAsync<PaymentExceedsRemainingException>(() => new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(21, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank))));
        await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(20, PaymentMethod.Bank, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank)));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "Kalan", [new(line.Id, 1)]));
        var totals = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync();
        Assert.Equal(0, totals.RemainingAmount); Assert.Equal(120, totals.RefundDueAmount); Assert.Equal(240, totals.ReturnedAmount); Assert.Equal(0, totals.AdjustedTotalAmount);
        Assert.Equal(-120, await db.PartyMovements.Where(x => x.ReceiptId == null).SumAsync(x => x.Amount));
        Assert.Equal(120, await db.SalePayments.SumAsync(x => x.Amount));
    }

    [PostgresFact]
    public async Task Concurrent_returns_cannot_exceed_original_quantity_and_identical_commands_post_once()
    {
        var (seed, sale) = await Seed(); var line = Assert.Single(sale.Lines);
        async Task<bool?> Post(Guid key, decimal quantity)
        {
            await using var db = ConcurrentContext(seed.TenantId);
            try { return (await new SaleReturnService(db).PostAsync(sale.Id, key, seed.UserId, new(Date, "İade", [new(line.Id, quantity)]))).Replayed; }
            catch (ReturnExceedsQuantityException) { return null; }
        }
        var results = await Task.WhenAll(Post(Guid.NewGuid(), 1.5m), Post(Guid.NewGuid(), 1.5m));
        Assert.Single(results, x => x.HasValue); Assert.Single(results, x => !x.HasValue);
        var key = Guid.NewGuid(); var same = await Task.WhenAll(Post(key, 0.5m), Post(key, 0.5m));
        Assert.Single(same, x => x == true); Assert.Single(same, x => x == false);
        await using var check = database.Context(seed.TenantId);
        Assert.Equal(2, await check.SaleReturnLines.SumAsync(x => x.Quantity)); Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
        Assert.Equal(2, await check.ReturnOutbox.CountAsync());
    }

    [PostgresFact]
    public async Task Return_and_collection_share_lock_and_always_leave_a_valid_settlement()
    {
        var (seed, sale) = await Seed(); var line = Assert.Single(sale.Lines);
        async Task Return() { await using var db = ConcurrentContext(seed.TenantId); await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "İade", [new(line.Id, 1)])); }
        async Task Pay() { await using var db = ConcurrentContext(seed.TenantId); try { await new SalePaymentService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(240, PaymentMethod.Cash, Date, AccountId: TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash))); } catch (PaymentExceedsRemainingException) { } }
        await Task.WhenAll(Return(), Pay());
        await using var check = database.Context(seed.TenantId); var totals = await SaleSettlementQuery.Read(check, [sale.Id]).SingleAsync();
        Assert.Equal(120, totals.ReturnedAmount); Assert.Equal(9, await check.StockMovements.SumAsync(x => x.Quantity));
        Assert.True(totals.PaidAmount is 0 or 240);
        Assert.Equal(totals.AdjustedTotalAmount - totals.PaidAmount, totals.RemainingAmount - totals.RefundDueAmount);
    }

    [PostgresFact]
    public async Task Outbox_failure_rolls_back_return_stock_and_debt_and_key_can_retry()
    {
        var (seed, sale) = await Seed(); var key = Guid.NewGuid(); var input = new PostSaleReturn(Date, "İade", [new(Assert.Single(sale.Lines).Id, 1)]);
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_return() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_return BEFORE INSERT ON islek.return_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_return();
            """);
        try
        {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SaleReturnService(db).PostAsync(sale.Id, key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId);
            Assert.Empty(await check.SaleReturns.ToArrayAsync()); Assert.Empty(await check.SaleReturnLines.ToArrayAsync()); Assert.Empty(await check.ReturnOutbox.ToArrayAsync());
            Assert.Empty(await check.PartyMovements.Where(x => x.ReturnId != null).ToArrayAsync()); Assert.Empty(await check.StockMovements.Where(x => x.ReturnLineId != null).ToArrayAsync());
            Assert.Equal(8, await check.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(240, await check.PartyMovements.Where(x => x.ReceiptId == null).SumAsync(x => x.Amount));
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_return ON islek.return_outbox; DROP FUNCTION islek.fail_return();"); }
        await using var retry = database.Context(seed.TenantId);
        Assert.Equal(1, (await new SaleReturnService(retry).PostAsync(sale.Id, key, seed.UserId, input)).Return.Sequence);
    }

    [PostgresFact]
    public async Task Original_line_identity_price_and_tenant_boundaries_are_enforced()
    {
        var (seed, sale) = await Seed(twoLines: true); await using var db = database.Context(seed.TenantId); var lines = sale.Lines.OrderBy(x => x.Position).ToArray();
        var service = new SaleReturnService(db); var input = new PostSaleReturn(Date, "İade", [new(lines[1].Id, 1)]);
        Assert.Equal(240, (await service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input)).Return.TotalAmount);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(lines[0].Id, 0.5m), new(lines[0].Id, 0.5m)] }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(Guid.NewGuid(), 1)] }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { Lines = [new(lines[0].Id, 0.00001m)] }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, input with { OperationDate = Date.AddDays(-1) }));
        var other = await database.SeedTenantAsync(withFinancialAccounts: true); await using var foreign = database.Context(other.TenantId);
        await Assert.ThrowsAsync<ReturnSaleNotFoundException>(() => new SaleReturnService(foreign).PostAsync(sale.Id, Guid.NewGuid(), other.UserId, input));
        Assert.Empty(await foreign.SaleReturns.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await foreign.SaleReturnLines.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await foreign.ReturnOutbox.IgnoreQueryFilters().ToArrayAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.sale_returns")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }
}
