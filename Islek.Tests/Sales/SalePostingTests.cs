using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Islek.Infrastructure.Sales;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class SalePostingTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 18);
    private async Task<(SeededTenant Seed, Guid Party)> Stock(decimal quantity = 10, decimal price = 120)
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var party = (await db.Parties.SingleAsync()).Id;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, quantity, price, 20, PriceMode.TaxInclusive)]));
        return (seed, party);
    }
    private static PostSale Input(Guid party, Guid product, decimal quantity = 2) => new(party, Date, "SATIS-01", [new(product, quantity, 120, 20, PriceMode.TaxInclusive)]);
    private IslekDbContext ConcurrentContext(Guid tenant) => new(new DbContextOptionsBuilder<IslekDbContext>()
        .UseNpgsql(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options, new TestTenantContext(tenant));

    [PostgresFact]
    public async Task Sale_posts_customer_debt_stock_cost_and_outbox_once_and_freezes_snapshots()
    {
        var (seed, party) = await Stock(); await using var db = database.Context(seed.TenantId);
        var service = new SaleService(db); var key = Guid.NewGuid(); var input = Input(party, seed.ProductId);
        var (sale, replayed) = await service.PostAsync(key, seed.UserId, input);
        Assert.False(replayed); Assert.Equal("ST-2026-000001", sale.Number);
        Assert.Equal(200, sale.NetAmount); Assert.Equal(40, sale.TaxAmount); Assert.Equal(240, sale.TotalAmount);
        Assert.Equal(100, sale.Lines[0].UnitCost); Assert.Equal(200, sale.Lines[0].NetCost);
        Assert.Equal(8, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(800, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.Equal(240, await db.PartyMovements.Where(x => x.SaleId != null).SumAsync(x => x.Amount));
        Assert.Equal(-1200, await db.PartyMovements.Where(x => x.ReceiptId != null).SumAsync(x => x.Amount));
        Assert.True((await service.PostAsync(key, seed.UserId, input)).Replayed);
        await Assert.ThrowsAsync<SaleConflictException>(() => service.PostAsync(key, seed.UserId, input with { Reference = "other" }));
        Assert.Equal(1, await db.Sales.CountAsync()); Assert.Equal(1, await db.SaleOutbox.CountAsync());
        var product = await db.Products.SingleAsync(); product.Rename("Yeni ad"); product.SetSellingPrice(999, 10, PriceMode.TaxExclusive); await db.SaveChangesAsync();
        var persisted = await db.SaleLines.AsNoTracking().SingleAsync(); Assert.Equal("Telefon kılıfı", persisted.Name); Assert.Equal(120, persisted.UnitPrice);
        db.ChangeTracker.Clear(); db.Entry(await db.Sales.SingleAsync()).Property(x => x.Reference).CurrentValue = "edit";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task New_purchase_changes_remaining_weighted_average_but_not_prior_sale_cost_and_depletion_leaves_zero_value()
    {
        var (seed, party) = await Stock(); await using var db = database.Context(seed.TenantId);
        var first = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, Input(party, seed.ProductId))).Sale;
        await new GoodsReceiptService(db).PostAsync(Guid.NewGuid(), seed.UserId, new(party, Date, null, [new(seed.ProductId, 2, 240, 20, PriceMode.TaxInclusive)]));
        var second = (await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId, Input(party, seed.ProductId, 10))).Sale;
        Assert.Equal(100, first.Lines[0].UnitCost); Assert.Equal(120, second.Lines[0].UnitCost); Assert.Equal(1200, second.Lines[0].NetCost);
        Assert.Equal(0, await db.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost));
    }

    [PostgresFact]
    public async Task Repeated_product_lines_cannot_oversell_and_rounding_residual_is_consumed_exactly()
    {
        var (seed, party) = await Stock(3, 0.4m); // tax inclusive: 1.00 net value for all three units
        await using var db = database.Context(seed.TenantId); var service = new SaleService(db);
        var input = Input(party, seed.ProductId) with { Lines = [new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive), new(seed.ProductId, 2, 120, 20, PriceMode.TaxInclusive)] };
        await Assert.ThrowsAsync<InsufficientStockException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, input));
        Assert.Empty(await db.Sales.ToArrayAsync()); Assert.Empty(await db.PartyMovements.Where(x => x.SaleId != null).ToArrayAsync());
        var sale = (await service.PostAsync(Guid.NewGuid(), seed.UserId, input with { Lines = [new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive), new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive), new(seed.ProductId, 1, 120, 20, PriceMode.TaxInclusive)] })).Sale;
        Assert.Equal(1, sale.Lines.Sum(x => x.NetCost)); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost));
        Assert.Equal(0, await db.StockMovements.SumAsync(x => x.Quantity));
    }

    [PostgresFact]
    public async Task Concurrent_sales_cannot_sell_the_same_last_unit_and_duplicate_requests_replay_after_depletion()
    {
        var (seed, party) = await Stock(1); var input = Input(party, seed.ProductId, 1);
        async Task<Guid?> Post(Guid key)
        {
            await using var db = ConcurrentContext(seed.TenantId);
            try { return (await new SaleService(db).PostAsync(key, seed.UserId, input)).Sale.Id; }
            catch (InsufficientStockException) { return null; }
        }
        var results = await Task.WhenAll(Post(Guid.NewGuid()), Post(Guid.NewGuid()));
        var winner = Assert.Single(results, x => x.HasValue)!.Value;
        await using var check = database.Context(seed.TenantId);
        Assert.True((await new SaleService(check).PostAsync(winner, seed.UserId, input)).Replayed);
        Assert.Equal(0, await check.StockMovements.SumAsync(x => x.Quantity)); Assert.Equal(1, await check.Sales.CountAsync());
        Assert.Equal(120, await check.PartyMovements.Where(x => x.SaleId != null).SumAsync(x => x.Amount));
        Assert.Equal(1, await check.SaleOutbox.CountAsync());
        var (other, otherParty) = await Stock(1); var sameKey = Guid.NewGuid();
        async Task<bool> Duplicate()
        {
            await using var db = ConcurrentContext(other.TenantId);
            return (await new SaleService(db).PostAsync(sameKey, other.UserId, Input(otherParty, other.ProductId, 1))).Replayed;
        }
        var duplicates = await Task.WhenAll(Duplicate(), Duplicate()); Assert.Single(duplicates, x => x); Assert.Single(duplicates, x => !x);
    }

    [PostgresFact]
    public async Task Sales_wait_for_the_same_inventory_lock_as_purchases()
    {
        var (seed, party) = await Stock(1);
        await using var held = ConcurrentContext(seed.TenantId); await using var transaction = await held.Database.BeginTransactionAsync();
        // Hold the existing purchase posting lock to establish deterministic overlap with a sale.
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"islek:goods-receipts:{seed.TenantId:D}"));
        var key = System.Buffers.Binary.BinaryPrimitives.ReadInt64BigEndian(bytes);
        await held.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})");
        await using var selling = ConcurrentContext(seed.TenantId);
        var saleTask = new SaleService(selling).PostAsync(Guid.NewGuid(), seed.UserId, Input(party, seed.ProductId, 1));
        // A separate connection must still be waiting while this transaction holds the shared posting lock.
        var completed = await Task.WhenAny(saleTask, Task.Delay(150)); Assert.NotSame(saleTask, completed);
        await transaction.CommitAsync(); await saleTask;
    }

    [PostgresFact]
    public async Task Service_sale_does_not_touch_stock_and_invalid_customer_or_cross_tenant_products_are_rejected()
    {
        var (seed, party) = await Stock(); var other = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId); var id = Guid.NewGuid();
        db.Products.Add(new Product(id, seed.TenantId, "HIZMET", "Hizmet", kind: ProductKind.Service));
        var supplier = new Party(Guid.NewGuid(), seed.TenantId, "TED", "Yalnız tedarikçi", false, true); db.Parties.Add(supplier); await db.SaveChangesAsync();
        var service = new SaleService(db); var input = Input(party, id, 1);
        var sale = (await service.PostAsync(Guid.NewGuid(), seed.UserId, input)).Sale;
        Assert.Equal(0, sale.Lines[0].NetCost); Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, input with { CustomerId = supplier.Id }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(Guid.NewGuid(), seed.UserId, Input(party, other.ProductId)));
        await using var foreign = database.Context(other.TenantId);
        Assert.Empty(await foreign.Sales.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await foreign.SaleLines.IgnoreQueryFilters().ToArrayAsync()); Assert.Empty(await foreign.SaleOutbox.IgnoreQueryFilters().ToArrayAsync());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.sales")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }

    [PostgresFact]
    public async Task Failure_after_stock_write_rolls_back_sale_receivable_stock_and_outbox_and_key_can_retry()
    {
        var (seed, party) = await Stock(); var key = Guid.NewGuid();
        await using var admin = database.Context(seed.TenantId, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_sale_event() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected failure'; END $$;
            CREATE TRIGGER fail_sale_event BEFORE INSERT ON islek.sale_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_sale_event();
            """);
        try
        {
            await using var db = database.Context(seed.TenantId);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SaleService(db).PostAsync(key, seed.UserId, Input(party, seed.ProductId)));
            await using var check = database.Context(seed.TenantId);
            Assert.Empty(await check.Sales.ToArrayAsync()); Assert.Empty(await check.SaleLines.ToArrayAsync()); Assert.Empty(await check.SaleOutbox.ToArrayAsync());
            Assert.Empty(await check.PartyMovements.Where(x => x.SaleId != null).ToArrayAsync());
            Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_sale_event ON islek.sale_outbox; DROP FUNCTION islek.fail_sale_event();"); }
        await using var retry = database.Context(seed.TenantId); Assert.Equal(1, (await new SaleService(retry).PostAsync(key, seed.UserId, Input(party, seed.ProductId))).Sale.Sequence);
    }
}
