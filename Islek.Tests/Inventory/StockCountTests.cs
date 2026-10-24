using Islek.Domain.Catalog;
using Islek.Domain.Inventory;
using Islek.Domain.Sales;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Inventory;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Inventory;

public sealed class StockCountTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private async Task<(SeededTenant Seed, Guid Party)> Seed(bool receipt = true)
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId); var party = (await db.Parties.SingleAsync()).Id;
        if (receipt) await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 10, 100, 20, PriceMode.TaxExclusive)]));
        return (seed, party);
    }
    private static async Task<PostStockCount> Input(IslekDbContext db, Guid productId, decimal quantity, decimal? cost = null)
    {
        var state = await StockStateQuery.ReadAsync(db, productId);
        return new(state.Quantity, state.Revision, quantity, Date, "Sayım farkı", cost);
    }
    private IslekDbContext ConcurrentContext(Guid tenant) => new(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(
        new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(tenant));

    [PostgresFact]
    public async Task Shortage_surplus_unchanged_and_zero_counts_update_cost_and_history_without_changing_party_debt()
    {
        var (seed, _) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new StockCountService(db);
        var key = Guid.NewGuid(); var input = await Input(db, seed.ProductId, 8);
        var first = await service.PostAsync(seed.ProductId, key, seed.UserId, input);
        Assert.False(first.Replayed); Assert.Equal("SS-2026-000001", first.Count.Number); Assert.Equal(-2, first.Count.Difference); Assert.Equal(-200, first.Count.NetCost);
        Assert.Equal("İşletme sahibi", first.Count.CreatedByName);
        Assert.Equal(8, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(800, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.True((await service.PostAsync(seed.ProductId, key, seed.UserId, input with { CountedQuantity = 8.0000m })).Replayed);
        await Assert.ThrowsAsync<StockCountConflictException>(() => service.PostAsync(seed.ProductId, key, seed.UserId, input with { Reason = "Farklı" }));
        await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, await Input(db, seed.ProductId, 11));
        Assert.Equal(1100, await db.StockMovements.SumAsync(x => x.NetCost));
        var unchanged = (await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, await Input(db, seed.ProductId, 11))).Count;
        Assert.Equal(0, unchanged.Difference); Assert.Equal(0, unchanged.NetCost);
        await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, await Input(db, seed.ProductId, 0));
        Assert.Equal(0, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.Equal(-1200, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Single(await db.PartyMovements.ToListAsync());
        var history = (await new StockMovementQuery(db).ReadAsync(seed.ProductId))!;
        var counts = history.Entries.Where(x => x.Type == StockEntryType.StockCount).ToList(); Assert.Equal(4, counts.Count);
        Assert.All(counts, x => { Assert.Null(x.PartyId); Assert.Null(x.PartyName); Assert.Equal(seed.UserId, x.CreatedByUserId); Assert.Equal("İşletme sahibi", x.RecordedBy); });
        Assert.Equal(0, history.CurrentQuantity); Assert.Equal(4, await db.StockCountOutbox.CountAsync());
        Assert.True((await service.PostAsync(seed.ProductId, key, seed.UserId, input)).Replayed);
        db.ChangeTracker.Clear(); var posted = await db.StockCounts.FirstAsync(); db.Remove(posted);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Empty_stock_requires_explicit_cost_and_full_depletion_consumes_remaining_cents()
    {
        var (seed, party) = await Seed(receipt: false); await using var db = database.Context(seed.TenantId); var service = new StockCountService(db);
        var input = await Input(db, seed.ProductId, 3);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input));
        await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input with { InitialUnitCost = 0.3333m });
        Assert.Equal(1, await db.StockMovements.SumAsync(x => x.NetCost));
        var shortage = (await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, await Input(db, seed.ProductId, 1))).Count;
        Assert.Equal(-0.67m, shortage.NetCost); Assert.Equal(0.33m, await db.StockMovements.SumAsync(x => x.NetCost));
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive)]))).Sale;
        Assert.Equal(0.33m, Assert.Single(sale.Lines).NetCost); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost));
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "İade", [new(Assert.Single(sale.Lines).Id, 1)]));
        var depleted = (await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, await Input(db, seed.ProductId, 0))).Count;
        Assert.Equal(-0.33m, depleted.NetCost); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost));
        await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, await Input(db, seed.ProductId, 1, 0));
        Assert.Equal(1, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost));
    }

    [PostgresFact]
    public async Task Concurrent_counts_reject_stale_stock_and_identical_keys_post_once()
    {
        var (seed, _) = await Seed(); PostStockCount input;
        await using (var db = database.Context(seed.TenantId)) input = await Input(db, seed.ProductId, 8);
        async Task<bool?> Post(Guid key, PostStockCount command)
        {
            await using var db = ConcurrentContext(seed.TenantId);
            try { return (await new StockCountService(db).PostAsync(seed.ProductId, key, seed.UserId, command)).Replayed; }
            catch (StockChangedException) { return null; }
        }
        var results = await Task.WhenAll(Post(Guid.NewGuid(), input), Post(Guid.NewGuid(), input with { CountedQuantity = 9 }));
        Assert.Single(results, x => x.HasValue); Assert.Single(results, x => !x.HasValue);
        await using (var db = database.Context(seed.TenantId)) input = await Input(db, seed.ProductId, 7);
        var key = Guid.NewGuid(); var same = await Task.WhenAll(Post(key, input), Post(key, input));
        Assert.Single(same, x => x == true); Assert.Single(same, x => x == false);
        await using var check = database.Context(seed.TenantId);
        Assert.Equal(7, await check.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(700, await check.StockMovements.SumAsync(x => x.NetCost));
        Assert.Equal(2, await check.StockCounts.CountAsync()); Assert.Equal(2, await check.StockCountOutbox.CountAsync());
    }

    [PostgresFact]
    public async Task Concurrent_sale_and_count_cannot_overwrite_a_sale_or_sell_counted_missing_stock()
    {
        var (seed, party) = await Seed(); PostStockCount input;
        await using (var db = database.Context(seed.TenantId)) input = await Input(db, seed.ProductId, 0);
        async Task<bool> Count() { await using var db = ConcurrentContext(seed.TenantId); try { await new StockCountService(db).PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input); return true; } catch (StockChangedException) { return false; } }
        async Task<bool> Sale() { await using var db = ConcurrentContext(seed.TenantId); try { await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 9, 120, 20, PriceMode.TaxInclusive)])); return true; } catch (InsufficientStockException) { return false; } }
        var results = await Task.WhenAll(Count(), Sale()); Assert.Single(results, x => x); Assert.Single(results, x => !x);
        await using var check = database.Context(seed.TenantId); var quantity = await check.StockMovements.SumAsync(x => x.Quantity);
        Assert.True(quantity is 0 or 1); Assert.Equal(quantity * 100, await check.StockMovements.SumAsync(x => x.NetCost));
    }

    [PostgresFact]
    public async Task Returning_to_same_quantity_still_invalidates_an_old_count_snapshot()
    {
        var (seed, party) = await Seed(); await using var db = database.Context(seed.TenantId); var input = await Input(db, seed.ProductId, 8);
        var sale = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive)]))).Sale;
        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(Date, "İade", [new(Assert.Single(sale.Lines).Id, 1)]));
        Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity));
        await Assert.ThrowsAsync<StockChangedException>(() => new StockCountService(db).PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input));
        Assert.Empty(await db.StockCounts.ToListAsync());
    }

    [PostgresFact]
    public async Task Outbox_failure_rolls_back_count_quantity_and_cost_then_same_key_can_retry()
    {
        var (seed, _) = await Seed(); var key = Guid.NewGuid(); PostStockCount input;
        await using (var db = database.Context(seed.TenantId)) input = await Input(db, seed.ProductId, 8);
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_count() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_count BEFORE INSERT ON islek.stock_count_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_count();
            """);
        try
        {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new StockCountService(db).PostAsync(seed.ProductId, key, seed.UserId, input));
            await using var check = database.Context(seed.TenantId);
            Assert.Empty(await check.StockCounts.ToListAsync()); Assert.Empty(await check.StockCountOutbox.ToListAsync());
            Assert.Empty(await check.StockMovements.Where(x => x.CountId != null).ToListAsync());
            Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(1000, await check.StockMovements.SumAsync(x => x.NetCost));
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_count ON islek.stock_count_outbox; DROP FUNCTION islek.fail_count();"); }
        await using var retry = database.Context(seed.TenantId);
        Assert.Equal(1, (await new StockCountService(retry).PostAsync(seed.ProductId, key, seed.UserId, input)).Count.Sequence);
    }

    [PostgresFact]
    public async Task Invalid_quantities_dates_cost_overrides_and_foreign_or_service_products_are_rejected()
    {
        var (seed, _) = await Seed(); var other = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var service = new StockCountService(db); var input = await Input(db, seed.ProductId, 8);
        foreach (var quantity in new[] { -1m, 1000001m, 1.00001m })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input with { CountedQuantity = quantity }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input with { Reason = " " }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input with { OperationDate = Date.AddDays(-1) }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input with { InitialUnitCost = 1 }));
        var product = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service); db.Products.Add(product); await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(product.Id, Guid.NewGuid(), seed.UserId, input with { ExpectedQuantity = 0, ExpectedRevision = 0 }));
        await service.PostAsync(seed.ProductId, Guid.NewGuid(), seed.UserId, input);
        await using var foreign = database.Context(other.TenantId);
        await Assert.ThrowsAsync<CountProductNotFoundException>(() => new StockCountService(foreign).PostAsync(seed.ProductId, Guid.NewGuid(), other.UserId, input));
        Assert.Empty(await foreign.StockCounts.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await foreign.StockCountOutbox.IgnoreQueryFilters().ToListAsync());
        await using var none = database.Context(null); Assert.Empty(await none.StockCounts.IgnoreQueryFilters().ToListAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.stock_counts")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }
}
