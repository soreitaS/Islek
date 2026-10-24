using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Inventory;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Inventory;

public sealed record PostStockCount(decimal ExpectedQuantity, long ExpectedRevision, decimal CountedQuantity, DateOnly OperationDate, string Reason, decimal? InitialUnitCost = null);
public sealed class StockCountConflictException : Exception;
public sealed class StockChangedException : Exception;
public sealed class CountProductNotFoundException : Exception;

public sealed class StockCountService(IslekDbContext db)
{
    public async Task<(StockCount Count, bool Replayed)> PostAsync(Guid productId, Guid key, Guid userId, PostStockCount input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || userId == Guid.Empty || productId == Guid.Empty || input.ExpectedQuantity < 0 || input.ExpectedRevision < 0 ||
            decimal.Round(input.ExpectedQuantity, 4) != input.ExpectedQuantity || input.CountedQuantity is < 0 or > 1000000 || decimal.Round(input.CountedQuantity, 4) != input.CountedQuantity ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 500)
            throw new ArgumentException("Geçerli stok bilgisi, sayılan miktar ve sayım nedeni gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        static string Number(decimal n) => n.ToString("G29", CultureInfo.InvariantCulture);
        var json = JsonSerializer.Serialize(new { ProductId = productId, ExpectedQuantity = Number(input.ExpectedQuantity), input.ExpectedRevision,
            CountedQuantity = Number(input.CountedQuantity), input.OperationDate, Reason = input.Reason.Trim(), InitialUnitCost = input.InitialUnitCost is { } cost ? Number(cost) : null });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.StockCounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new StockCountConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == productId, ct) ?? throw new CountProductNotFoundException();
        var state = await StockStateQuery.ReadAsync(db, productId, ct);
        if (state.Quantity != input.ExpectedQuantity || state.Revision != input.ExpectedRevision) throw new StockChangedException();
        var sequence = checked((await db.StockCounts.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var userName = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
        var count = new StockCount(key, tenant, userId, userName, product, input.OperationDate, state.MinimumDate, sequence,
            input.Reason, hash, state.Revision, state.Quantity, state.Value, input.CountedQuantity, input.InitialUnitCost);
        db.StockCounts.Add(count); db.StockMovements.Add(new StockMovement(count)); db.StockCountOutbox.Add(new StockCountOutboxEvent(count));
        await db.SaveChangesAsync(ct);
        var persisted = await db.StockCounts.AsNoTracking().SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
}
