using System.Data;
using Islek.Domain.Catalog;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Catalog;

public enum StockEntryType { GoodsReceipt, Sale, SaleReturn, StockCount, PurchaseReturn }
public sealed record StockEntry(Guid MovementId, Guid DocumentId, Guid DocumentLineId, string DocumentNumber, StockEntryType Type,
    DateOnly OperationDate, DateTimeOffset RecordedAtUtc, Guid? PartyId, string? PartyName, string? Reference,
    string? RelatedSaleNumber, Guid CreatedByUserId, string? RecordedBy, decimal Quantity, decimal Incoming, decimal Outgoing, decimal Balance);
public sealed record StockHistory(Guid ProductId, string Sku, string Name, string Unit, DateOnly? From, DateOnly? To,
    decimal OpeningQuantity, decimal IncomingTotal, decimal OutgoingTotal, decimal ClosingQuantity, decimal CurrentQuantity,
    decimal PageOpeningQuantity, int TotalCount, int Offset, int Limit, bool HasMore, List<StockEntry> Entries);

public sealed class StockMovementQuery(IslekDbContext db)
{
    public async Task<StockHistory?> ReadAsync(Guid productId, DateOnly? from = null, DateOnly? to = null,
        int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (offset < 0 || limit is < 1 or > 100 || (from.HasValue && to.HasValue && from > to))
            throw new ArgumentException("Tarih aralığı veya sayfalama geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(x => x.Id == productId, ct);
        if (product is null) return null;
        if (product.Kind != ProductKind.Stock) throw new ArgumentException("Hizmet kartlarının stok hareketi bulunmaz.");
        var movements = db.StockMovements.AsNoTracking().Where(x => x.ProductId == productId);
        var receipts = from m in movements
            join l in db.GoodsReceiptLines.AsNoTracking() on new { m.TenantId, Id = m.ReceiptLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join r in db.GoodsReceipts.AsNoTracking() on new { l.TenantId, Id = l.ReceiptId } equals new { r.TenantId, r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentLineId = l.Id, DocumentNumber = r.Number, Type = StockEntryType.GoodsReceipt,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, PartyId = (Guid?)r.SupplierId, PartyName = r.SupplierName,
                Reference = r.Reference, RelatedSaleNumber = null, CreatedByUserId = r.CreatedByUserId, RecordedBy = null, Quantity = m.Quantity };
        var sales = from m in movements
            join l in db.SaleLines.AsNoTracking() on new { m.TenantId, Id = m.SaleLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join s in db.Sales.AsNoTracking() on new { l.TenantId, Id = l.SaleId } equals new { s.TenantId, s.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = s.Id, DocumentLineId = l.Id, DocumentNumber = s.Number, Type = StockEntryType.Sale,
                OperationDate = s.OperationDate, RecordedAtUtc = m.CreatedAtUtc, PartyId = (Guid?)s.CustomerId, PartyName = s.CustomerName,
                Reference = s.Reference, RelatedSaleNumber = null, CreatedByUserId = s.CreatedByUserId, RecordedBy = null, Quantity = m.Quantity };
        var returns = from m in movements
            join l in db.SaleReturnLines.AsNoTracking() on new { m.TenantId, Id = m.ReturnLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join r in db.SaleReturns.AsNoTracking() on new { l.TenantId, Id = l.ReturnId } equals new { r.TenantId, r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentLineId = l.Id, DocumentNumber = r.Number, Type = StockEntryType.SaleReturn,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, PartyId = (Guid?)r.CustomerId, PartyName = r.CustomerName,
                Reference = r.Reason, RelatedSaleNumber = r.SaleNumber, CreatedByUserId = r.CreatedByUserId, RecordedBy = null, Quantity = m.Quantity };
        // Never project prices or cost snapshots into the history contract.
        var counts = from m in movements
            join c in db.StockCounts.AsNoTracking() on new { m.TenantId, Id = m.CountId } equals new { c.TenantId, Id = (Guid?)c.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = c.Id, DocumentLineId = c.Id, DocumentNumber = c.Number, Type = StockEntryType.StockCount,
                OperationDate = c.OperationDate, RecordedAtUtc = m.CreatedAtUtc, PartyId = null, PartyName = null,
                Reference = c.Reason, RelatedSaleNumber = null, CreatedByUserId = c.CreatedByUserId, RecordedBy = c.CreatedByName, Quantity = m.Quantity };
        var purchaseReturns = from m in movements
            join l in db.PurchaseReturnLines.AsNoTracking() on new { m.TenantId, Id = m.PurchaseReturnLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join r in db.PurchaseReturns.AsNoTracking() on new { l.TenantId, Id = l.ReturnId } equals new { r.TenantId, r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentLineId = l.Id, DocumentNumber = r.Number, Type = StockEntryType.PurchaseReturn,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, PartyId = (Guid?)r.SupplierId, PartyName = r.SupplierName,
                Reference = r.Reason, RelatedSaleNumber = null, CreatedByUserId = r.CreatedByUserId, RecordedBy = r.CreatedByName, Quantity = m.Quantity };
        var all = receipts.Concat(sales).Concat(returns).Concat(counts).Concat(purchaseReturns);
        var current = await movements.SumAsync(x => (decimal?)x.Quantity, ct) ?? 0;
        var opening = from.HasValue ? await all.Where(x => x.OperationDate < from.Value).SumAsync(x => (decimal?)x.Quantity, ct) ?? 0 : 0;
        var period = all;
        if (from.HasValue) period = period.Where(x => x.OperationDate >= from.Value);
        if (to.HasValue) period = period.Where(x => x.OperationDate <= to.Value);
        var totals = await period.GroupBy(x => 1).Select(g => new { Count = g.Count(),
            Incoming = g.Sum(x => x.Quantity > 0 ? x.Quantity : 0), Outgoing = g.Sum(x => x.Quantity < 0 ? -x.Quantity : 0) }).SingleOrDefaultAsync(ct);
        var ordered = period.OrderBy(x => x.OperationDate).ThenBy(x => x.RecordedAtUtc).ThenBy(x => x.MovementId);
        var preceding = offset > 0 ? await ordered.Take(offset).SumAsync(x => (decimal?)x.Quantity, ct) ?? 0 : 0;
        var rows = await ordered.Skip(offset).Take(limit).ToListAsync(ct);
        var balance = opening + preceding;
        var entries = rows.Select(x => new StockEntry(x.MovementId, x.DocumentId, x.DocumentLineId, x.DocumentNumber, x.Type,
            x.OperationDate, x.RecordedAtUtc, x.PartyId, x.PartyName, x.Reference, x.RelatedSaleNumber, x.CreatedByUserId, x.RecordedBy,
            x.Quantity, Math.Max(0, x.Quantity), Math.Max(0, -x.Quantity), balance += x.Quantity)).ToList();
        await transaction.CommitAsync(ct);
        var count = totals?.Count ?? 0; var incoming = totals?.Incoming ?? 0; var outgoing = totals?.Outgoing ?? 0;
        return new(product.Id, product.Sku, product.Name, product.Unit, from, to, opening, incoming, outgoing,
            opening + incoming - outgoing, current, opening + preceding, count, offset, limit, (long)offset + rows.Count < count, entries);
    }
    private sealed class SourceRow
    {
        public Guid MovementId { get; init; }
        public Guid DocumentId { get; init; }
        public Guid DocumentLineId { get; init; }
        public string DocumentNumber { get; init; } = "";
        public StockEntryType Type { get; init; }
        public DateOnly OperationDate { get; init; }
        public DateTimeOffset RecordedAtUtc { get; init; }
        public Guid? PartyId { get; init; }
        public string? PartyName { get; init; }
        public string? Reference { get; init; }
        public string? RelatedSaleNumber { get; init; }
        public Guid CreatedByUserId { get; init; }
        public string? RecordedBy { get; init; }
        public decimal Quantity { get; init; }
    }
}
