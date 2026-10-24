using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Purchasing;

public sealed record ReceiveGoods(Guid SupplierId, DateOnly OperationDate, string? Reference, IReadOnlyList<ReceiptLineInput> Lines);
public sealed class ReceiptConflictException : Exception;

public sealed class GoodsReceiptService(IslekDbContext db)
{
    public async Task<(GoodsReceipt Receipt, bool Replayed)> PostAsync(Guid requestId, Guid userId, ReceiveGoods input, CancellationToken ct = default)
    {
        if (requestId == Guid.Empty || userId == Guid.Empty || input.SupplierId == Guid.Empty || input.Lines is null || input.Lines.Count is < 1 or > 100)
            throw new ArgumentException("Tedarikçi ve 1–100 ürün satırı gereklidir.");
        var tenantId = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var hash = Hash(input);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenantId, ct);
        var existing = await db.GoodsReceipts.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == requestId, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new ReceiptConflictException();
            await transaction.CommitAsync(ct);
            return (existing, true);
        }
        var supplier = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.SupplierId, ct)
            ?? throw new ArgumentException("Bu işletmede tedarikçi bulunamadı.");
        var ids = input.Lines.Select(x => x.ProductId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        if (products.Count != ids.Length) throw new ArgumentException("Bir veya daha fazla ürün bu işletmede bulunamadı.");
        var last = await db.GoodsReceipts.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0;
        var receipt = new GoodsReceipt(requestId, tenantId, userId, supplier, input.OperationDate, checked(last + 1), hash,
            input.Reference, input.Lines.Select(x => (products[x.ProductId], x)).ToArray());
        db.GoodsReceipts.Add(receipt);
        db.StockMovements.AddRange(receipt.Lines.Select(x => new StockMovement(x)));
        db.PartyMovements.Add(new PartyMovement(receipt));
        db.ReceiptOutbox.Add(new ReceiptOutboxEvent(receipt));
        await db.SaveChangesAsync(ct);
        // Read database-normalized decimal scales and timestamp precision for identical replay responses.
        var persisted = await db.GoodsReceipts.AsNoTracking().Include(x => x.Lines).SingleAsync(x => x.Id == receipt.Id, ct);
        await transaction.CommitAsync(ct);
        return (persisted, false);
    }

    private static string Hash(ReceiveGoods input)
    {
        static string Decimal(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
        var canonical = JsonSerializer.Serialize(new
        {
            input.SupplierId, input.OperationDate, Reference = input.Reference?.Trim() ?? "",
            Lines = input.Lines.Select(x => new { x.ProductId, Quantity = Decimal(x.Quantity), UnitPrice = Decimal(x.UnitPrice),
                TaxRate = Decimal(x.TaxRate), x.PriceMode })
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
