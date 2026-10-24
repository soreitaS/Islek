using Islek.Domain.Catalog;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Inventory;
using Islek.Infrastructure.Persistence;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class MinimumStockDomainTests
{
    [Theory]
    [InlineData(-1)]
    [InlineData(1000001)]
    [InlineData(0.00001)]
    public void Invalid_minimums_are_rejected(decimal value)
    {
        var product = new Product(Guid.NewGuid(), Guid.NewGuid(), "P", "Ürün");
        Assert.Throws<ArgumentException>(() => product.SetMinimumStockQuantity(value)); Assert.Null(product.MinimumStockQuantity);
    }
    [Fact]
    public void Minimum_can_be_fractional_zero_or_disabled_and_services_cannot_have_one()
    {
        var product = new Product(Guid.NewGuid(), Guid.NewGuid(), "P", "Ürün");
        product.SetMinimumStockQuantity(2.1234m); Assert.Equal(2.1234m, product.MinimumStockQuantity);
        product.SetMinimumStockQuantity(0); Assert.Equal(0, product.MinimumStockQuantity);
        product.SetMinimumStockQuantity(null); Assert.Null(product.MinimumStockQuantity);
        var service = new Product(Guid.NewGuid(), Guid.NewGuid(), "S", "Hizmet", kind: ProductKind.Service);
        Assert.Throws<ArgumentException>(() => service.SetMinimumStockQuantity(0)); service.SetMinimumStockQuantity(null);
    }
}

public sealed class StockAlertsTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Date = new(2026, 10, 19);
    private static async Task SetQuantity(IslekDbContext db, SeededTenant seed, Guid id, decimal quantity)
    {
        var current = await StockStateQuery.ReadAsync(db, id);
        await new StockCountService(db).PostAsync(id, Guid.NewGuid(), seed.UserId,
            new(current.Quantity, current.Revision, quantity, Date, "Sayım", current.Quantity == 0 && quantity > 0 ? 1 : null));
    }
    [PostgresFact]
    public async Task Alerts_distinguish_low_zero_equal_disabled_and_services_using_current_stock()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var main = await db.Products.SingleAsync(); main.SetMinimumStockQuantity(5); await db.SaveChangesAsync();
        await SetQuantity(db, seed, main.Id, 5);
        var query = new StockAlertsQuery(db); Assert.Empty((await query.ReadAsync()).Entries); // equality is healthy
        await SetQuantity(db, seed, main.Id, 3);
        var low = await query.ReadAsync(); Assert.Equal(1, low.LowCount); Assert.Equal(0, low.OutOfStockCount);
        Assert.Equal(StockStatus.Low, Assert.Single(low.Entries).Status); Assert.Equal(2, low.Entries[0].ReplenishmentQuantity);
        main.SetMinimumStockQuantity(null); await db.SaveChangesAsync(); Assert.Empty((await query.ReadAsync()).Entries);
        await SetQuantity(db, seed, main.Id, 0);
        var empty = await query.ReadAsync(); Assert.Equal(StockStatus.OutOfStock, Assert.Single(empty.Entries).Status); Assert.Equal(0, empty.LowCount); Assert.Equal(1, empty.OutOfStockCount); Assert.Null(empty.Entries[0].ReplenishmentQuantity);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "SERVICE", "Hizmet", kind: ProductKind.Service); db.Products.Add(service); await db.SaveChangesAsync();
        Assert.Single((await query.ReadAsync()).Entries);
        main.SetMinimumStockQuantity(0); await db.SaveChangesAsync(); Assert.Single((await query.ReadAsync()).Entries);
        await SetQuantity(db, seed, main.Id, 1); Assert.Empty((await query.ReadAsync()).Entries);
        main.SetMinimumStockQuantity(2); await db.SaveChangesAsync();
        Assert.Single((await query.ReadAsync(StockAlertFilter.Low)).Entries); Assert.Empty((await query.ReadAsync(StockAlertFilter.OutOfStock)).Entries);
        await using (var admin = database.Context(seed.TenantId, admin: true)) await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.products SET is_active = false WHERE tenant_id = {seed.TenantId} AND id = {main.Id}");
        Assert.Empty((await query.ReadAsync()).Entries);
    }
    [PostgresFact]
    public async Task Alerts_include_products_beyond_first_hundred_and_have_stable_filtered_pages()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        db.Products.AddRange(Enumerable.Range(0, 110).Select(i => new Product(Guid.NewGuid(), seed.TenantId, $"A-{i:D3}", $"Ürün {i}")));
        var last = new Product(Guid.NewGuid(), seed.TenantId, "ZZZ-LAST", "Son ürün"); db.Products.Add(last); await db.SaveChangesAsync();
        Assert.DoesNotContain(last.Id, await db.Products.OrderBy(x => x.Sku).Take(100).Select(x => x.Id).ToListAsync());
        var query = new StockAlertsQuery(db); var ids = new List<Guid>();
        for (var offset = 0; offset < 112; offset += 50)
        {
            var page = await query.ReadAsync(offset: offset);
            Assert.Equal(112, page.TotalCount); Assert.Equal(112, page.OutOfStockCount); Assert.Equal(0, page.LowCount);
            ids.AddRange(page.Entries.Select(x => x.ProductId)); Assert.Equal(offset < 100, page.HasMore);
            var again = await query.ReadAsync(offset: offset); Assert.Equal(page.Entries.Select(x => x.ProductId), again.Entries.Select(x => x.ProductId));
        }
        Assert.Equal(112, ids.Distinct().Count()); Assert.Contains(last.Id, ids);
        var noneLow = await query.ReadAsync(StockAlertFilter.Low); Assert.Empty(noneLow.Entries); Assert.Equal(0, noneLow.TotalCount); Assert.Equal(112, noneLow.OutOfStockCount);
        var beyond = await query.ReadAsync(offset: int.MaxValue); Assert.Empty(beyond.Entries); Assert.False(beyond.HasMore);
    }
    [PostgresFact]
    public async Task Threshold_changes_preserve_stock_and_optimistic_concurrency_and_tenant_boundaries()
    {
        var seed = await database.SeedTenantAsync(); var other = await database.SeedTenantAsync();
        await using var first = database.Context(seed.TenantId); await using var second = database.Context(seed.TenantId);
        var product = await first.Products.SingleAsync(); var old = await second.Products.SingleAsync(); var version = product.Version;
        product.SetMinimumStockQuantity(5); await first.SaveChangesAsync(); Assert.NotEqual(version, product.Version);
        old.SetMinimumStockQuantity(8); await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
        Assert.Empty(await first.StockMovements.ToListAsync()); Assert.Empty(await first.PartyMovements.ToListAsync());
        await using var foreign = database.Context(other.TenantId);
        Assert.DoesNotContain((await new StockAlertsQuery(foreign).ReadAsync()).Entries, x => x.ProductId == seed.ProductId);
        await using var noTenant = database.Context(null); Assert.Empty((await new StockAlertsQuery(noTenant).ReadAsync()).Entries);
        var query = new StockAlertsQuery(first);
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(limit: 0));
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(offset: -1));
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync((StockAlertFilter)999));
    }
}
