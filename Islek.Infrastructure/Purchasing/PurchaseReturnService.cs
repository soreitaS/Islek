using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Infrastructure.Inventory;
using Islek.Infrastructure.Sales;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Purchasing;

public sealed record PostPurchaseReturn(DateOnly OperationDate, string Reason, IReadOnlyList<PurchaseReturnLineInput> Lines);
public sealed class PurchaseReturnConflictException : Exception;
public sealed class PurchaseReturnExceedsQuantityException : Exception;
public sealed class ReturnReceiptNotFoundException : Exception;

public sealed class PurchaseReturnService(IslekDbContext db)
{
    public async Task<(PurchaseReturn Return, bool Replayed)> PostAsync(Guid receiptId, Guid key, Guid userId, PostPurchaseReturn input, CancellationToken ct = default)
    {
        if (receiptId == Guid.Empty || key == Guid.Empty || userId == Guid.Empty || input.Lines.Count is < 1 or > 100 ||
            input.Lines.Any(x => x.ReceiptLineId == Guid.Empty || x.Quantity <= 0 || decimal.Round(x.Quantity, 4) != x.Quantity) ||
            input.Lines.Select(x => x.ReceiptLineId).Distinct().Count() != input.Lines.Count || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 500)
            throw new ArgumentException("İade nedeni ve tekrar etmeyen geçerli mal girişi satırları gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var canonical = JsonSerializer.Serialize(new { ReceiptId = receiptId, input.OperationDate, Reason = input.Reason.Trim(),
            Lines = input.Lines.OrderBy(x => x.ReceiptLineId).Select(x => new { x.ReceiptLineId, Quantity = x.Quantity.ToString("G29", CultureInfo.InvariantCulture) }) });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.PurchaseReturns.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new PurchaseReturnConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var receipt = await db.GoodsReceipts.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == receiptId, ct)
            ?? throw new ReturnReceiptNotFoundException();
        var previous = await db.PurchaseReturnLines.Where(x => x.ReceiptId == receiptId).GroupBy(x => x.ReceiptLineId)
            .Select(g => new { Id = g.Key, Quantity = g.Sum(x => x.Quantity), Net = g.Sum(x => x.NetAmount), Tax = g.Sum(x => x.TaxAmount), Cost = g.Sum(x => x.NetCost) })
            .ToDictionaryAsync(x => x.Id, ct);
        var sequence = checked((await db.PurchaseReturns.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var inventory = new Dictionary<Guid, StockState>();
        var document = new PurchaseReturn(key, tenant, userId, receipt, input.OperationDate, sequence, input.Reason, hash, await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct));
        foreach (var requested in input.Lines.OrderBy(x => x.ReceiptLineId))
        {
            var original = receipt.Lines.SingleOrDefault(x => x.Id == requested.ReceiptLineId)
                ?? throw new ArgumentException("İade satırı bu mal girişine ait olmalıdır.");
            var p = previous.GetValueOrDefault(original.Id);
            if (requested.Quantity > original.Quantity - (p?.Quantity ?? 0)) throw new PurchaseReturnExceedsQuantityException();
            if (!inventory.TryGetValue(original.ProductId, out var stock)) stock = await StockStateQuery.ReadAsync(db, original.ProductId, ct);
            if (input.OperationDate < stock.MinimumDate) throw new ArgumentException($"İade tarihi ürünün son stok işleminden önce olamaz ({stock.MinimumDate:yyyy-MM-dd}).");
            if (requested.Quantity > stock.Quantity) throw new InsufficientStockException($"{original.Sku} için stok yetersiz. Mevcut: {stock.Quantity} {original.Unit}.");
            var cost = requested.Quantity == stock.Quantity ? stock.Value : decimal.Round(stock.Value / stock.Quantity * requested.Quantity, 2, MidpointRounding.AwayFromZero);
            var line = document.AddLine(original, requested.Quantity, new(p?.Quantity ?? 0, p?.Net ?? 0, p?.Tax ?? 0, p?.Cost ?? 0), cost);
            inventory[original.ProductId] = stock with { Quantity = stock.Quantity - requested.Quantity, Value = stock.Value - cost };
            db.StockMovements.Add(new StockMovement(line));
        }
        db.PurchaseReturns.Add(document); db.PartyMovements.Add(new PartyMovement(document)); db.PurchaseReturnOutbox.Add(new PurchaseReturnOutboxEvent(document));
        await db.SaveChangesAsync(ct);
        var persisted = await db.PurchaseReturns.AsNoTracking().Include(x => x.Lines).SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
}
