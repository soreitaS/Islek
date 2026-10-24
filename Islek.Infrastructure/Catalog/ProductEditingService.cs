using Islek.Domain.Catalog;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Catalog;

public sealed class ProductChangedException : Exception;

public sealed class ProductEditingService(IslekDbContext db)
{
    public async Task<Product?> UpdateAsync(Guid id, uint version, Guid userId, string reason,
        Action<Product> edit, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Trim().Length > 500) throw new ArgumentException("Açıklama en fazla 500 karakter olabilir.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // Serialize archive and price edits with stock postings, including across application instances.
        await InventoryPostingLock.AcquireAsync(db, db.CurrentTenantId!.Value, ct);
        var product = await db.Products.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (product is null) return null;
        if (product.Version != version) throw new ProductChangedException();
        var before = ProductCardSnapshot.From(product);
        edit(product);
        if (before != ProductCardSnapshot.From(product))
        {
            var name = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
            db.ProductCardChanges.Add(new(product, userId, name, reason, before));
            db.Entry(product).Property(x => x.Version).OriginalValue = version;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { throw new ProductChangedException(); }
        }
        await transaction.CommitAsync(ct);
        return product;
    }
}
