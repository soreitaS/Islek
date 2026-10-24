using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Inventory;

public sealed record StockState(decimal Quantity, decimal Value, long Revision, DateOnly MinimumDate);
public static class StockStateQuery
{
    // Caller owns the read snapshot or the inventory posting lock.
    public static async Task<StockState> ReadAsync(IslekDbContext db, Guid productId, CancellationToken ct = default)
    {
        var movements = db.StockMovements.AsNoTracking().Where(x => x.ProductId == productId);
        var totals = await movements.GroupBy(x => 1).Select(g => new { Quantity = g.Sum(x => x.Quantity), Value = g.Sum(x => x.NetCost), Revision = g.LongCount() }).SingleOrDefaultAsync(ct);
        var receipts = from m in movements join l in db.GoodsReceiptLines on new { m.TenantId, Id = m.ReceiptLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join r in db.GoodsReceipts on new { l.TenantId, Id = l.ReceiptId } equals new { r.TenantId, r.Id } select (DateOnly?)r.OperationDate;
        var sales = from m in movements join l in db.SaleLines on new { m.TenantId, Id = m.SaleLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join s in db.Sales on new { l.TenantId, Id = l.SaleId } equals new { s.TenantId, s.Id } select (DateOnly?)s.OperationDate;
        var returns = from m in movements join l in db.SaleReturnLines on new { m.TenantId, Id = m.ReturnLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join r in db.SaleReturns on new { l.TenantId, Id = l.ReturnId } equals new { r.TenantId, r.Id } select (DateOnly?)r.OperationDate;
        var purchaseReturns = from m in movements join l in db.PurchaseReturnLines on new { m.TenantId, Id = m.PurchaseReturnLineId } equals new { l.TenantId, Id = (Guid?)l.Id }
            join r in db.PurchaseReturns on new { l.TenantId, Id = l.ReturnId } equals new { r.TenantId, r.Id } select (DateOnly?)r.OperationDate;
        var counts = db.StockCounts.Where(x => x.ProductId == productId).Select(x => (DateOnly?)x.OperationDate);
        var date = await receipts.Concat(sales).Concat(returns).Concat(purchaseReturns).Concat(counts).MaxAsync(ct) ?? new DateOnly(2000, 1, 1);
        return new(totals?.Quantity ?? 0, totals?.Value ?? 0, totals?.Revision ?? 0, date);
    }
}
