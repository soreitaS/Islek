using Islek.Domain.Catalog;
using Islek.Domain.Inventory;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Catalog;

public sealed class ProductCreationService(IslekDbContext db)
{
    public async Task CreateAsync(Product product, Guid userId, decimal quantity, decimal? unitCost, DateOnly? openingDate, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (quantity > 0)
        {
            await InventoryPostingLock.AcquireAsync(db, product.TenantId, cancellationToken);
            var date = openingDate!.Value;
            var sequence = checked((await db.StockCounts.Where(x => x.Year == date.Year).MaxAsync(x => (int?)x.Sequence, cancellationToken) ?? 0) + 1);
            var userName = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(cancellationToken);
            // A new product has no earlier movements. Its opening is an audited count from zero.
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { product.Id, Quantity = quantity, unitCost, Date = date })));
            var count = new StockCount(Guid.NewGuid(), product.TenantId, userId, userName, product, date,
                new DateOnly(2000, 1, 1), sequence, "Başlangıç stoğu", hash, 0, 0, 0, quantity, unitCost);
            db.StockCounts.Add(count);
            db.StockMovements.Add(new StockMovement(count));
            db.StockCountOutbox.Add(new StockCountOutboxEvent(count));
        }
        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
