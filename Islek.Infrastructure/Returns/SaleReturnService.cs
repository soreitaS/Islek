using Islek.Infrastructure.Sales;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Purchasing;
using Islek.Domain.Returns;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Returns;

public sealed record PostSaleReturn(DateOnly OperationDate, string Reason, IReadOnlyList<ReturnLineInput> Lines);
public sealed class ReturnConflictException : Exception;
public sealed class ReturnExceedsQuantityException : Exception;
public sealed class ReturnSaleNotFoundException : Exception;

public sealed class SaleReturnService(IslekDbContext db)
{
    public async Task<(SaleReturn Return, bool Replayed)> PostAsync(Guid saleId, Guid key, Guid userId, PostSaleReturn input, CancellationToken ct = default)
    {
        if (saleId == Guid.Empty || key == Guid.Empty || userId == Guid.Empty || input.Lines.Count is < 1 or > 100 ||
            input.Lines.Any(x => x.SaleLineId == Guid.Empty || x.Quantity <= 0 || decimal.Round(x.Quantity, 4) != x.Quantity) ||
            input.Lines.Select(x => x.SaleLineId).Distinct().Count() != input.Lines.Count || string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 500)
            throw new ArgumentException("İade nedeni ve tekrar etmeyen geçerli satış satırları gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var canonical = JsonSerializer.Serialize(new { SaleId = saleId, input.OperationDate, Reason = input.Reason.Trim(),
            Lines = input.Lines.OrderBy(x => x.SaleLineId).Select(x => new { x.SaleLineId, Quantity = x.Quantity.ToString("G29", CultureInfo.InvariantCulture) }) });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var access = await SalesAuthorization.RequireAsync(db, userId, SalesOperation.Return, ct);
        await SalesAuthorization.OwnSaleAsync(db, access, saleId, ct);
        var existing = await db.SaleReturns.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new ReturnConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var sale = await db.Sales.AsNoTracking().Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == saleId, ct)
            ?? throw new ReturnSaleNotFoundException();
        var previous = await db.SaleReturnLines.Where(x => x.SaleId == saleId).GroupBy(x => x.SaleLineId)
            .Select(g => new { Id = g.Key, Quantity = g.Sum(x => x.Quantity), Net = g.Sum(x => x.NetAmount), Tax = g.Sum(x => x.TaxAmount), Cost = g.Sum(x => x.NetCost), Discount = g.Sum(x => x.DiscountAmount), DiscountNet = g.Sum(x => x.DiscountNetAmount) })
            .ToDictionaryAsync(x => x.Id, ct);
        var sequence = checked((await db.SaleReturns.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var document = new SaleReturn(key, tenant, userId, sale, input.OperationDate, sequence, input.Reason, hash);
        foreach (var requested in input.Lines.OrderBy(x => x.SaleLineId))
        {
            var original = sale.Lines.SingleOrDefault(x => x.Id == requested.SaleLineId)
                ?? throw new ArgumentException("İade satırı bu satışa ait olmalıdır.");
            var p = previous.GetValueOrDefault(original.Id);
            if (requested.Quantity > original.Quantity - (p?.Quantity ?? 0)) throw new ReturnExceedsQuantityException();
            var line = document.AddLine(original, requested.Quantity, new(p?.Quantity ?? 0, p?.Net ?? 0, p?.Tax ?? 0, p?.Cost ?? 0, p?.Discount ?? 0, p?.DiscountNet ?? 0));
            if (line.Kind == ProductKind.Stock) db.StockMovements.Add(new StockMovement(line));
        }
        db.SaleReturns.Add(document); db.PartyMovements.Add(new PartyMovement(document)); db.ReturnOutbox.Add(new ReturnOutboxEvent(document));
        await db.SaveChangesAsync(ct);
        var persisted = await db.SaleReturns.AsNoTracking().Include(x => x.Lines).SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
}
