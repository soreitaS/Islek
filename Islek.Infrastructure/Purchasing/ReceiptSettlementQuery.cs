using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Purchasing;

public sealed class ReceiptSettlement
{
    public Guid ReceiptId { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal RefundedAmount { get; init; }
    public decimal NetPaidAmount => PaidAmount - RefundedAmount;
    public decimal ReturnedAmount { get; init; }
    public decimal AdjustedTotalAmount => TotalAmount - ReturnedAmount;
    public decimal RemainingAmount => Math.Max(0, AdjustedTotalAmount - NetPaidAmount);
    public decimal RefundDueAmount => Math.Max(0, NetPaidAmount - AdjustedTotalAmount);
}

public static class ReceiptSettlementQuery
{
    public static IQueryable<ReceiptSettlement> Read(IslekDbContext db, Guid[] ids) => db.GoodsReceipts.AsNoTracking().Where(x => ids.Contains(x.Id))
        .Select(r => new ReceiptSettlement { ReceiptId = r.Id, TotalAmount = r.TotalAmount,
            RefundedAmount = db.SupplierRefunds.Where(p => p.ReceiptId == r.Id).Sum(p => (decimal?)p.Amount) ?? 0,
            ReturnedAmount = db.PurchaseReturns.Where(p => p.ReceiptId == r.Id).Sum(p => (decimal?)p.TotalAmount) ?? 0,
            PaidAmount = db.SupplierPayments.Where(p => p.ReceiptId == r.Id).Sum(p => (decimal?)p.Amount) ?? 0 });
}
