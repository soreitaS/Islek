using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sales;

public sealed class SaleSettlement
{
    public Guid SaleId { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal PaidAmount { get; init; }
    public decimal ReturnedAmount { get; init; }
    public decimal RefundedAmount { get; init; }
    public decimal NetPaidAmount => PaidAmount - RefundedAmount;
    public decimal AdjustedTotalAmount => TotalAmount - ReturnedAmount;
    public decimal RemainingAmount => Math.Max(0, AdjustedTotalAmount - NetPaidAmount);
    public decimal RefundDueAmount => Math.Max(0, NetPaidAmount - AdjustedTotalAmount);
}

public static class SaleSettlementQuery
{
    public static IQueryable<SaleSettlement> Read(IslekDbContext db, Guid[] ids) => db.Sales.AsNoTracking().Where(x => ids.Contains(x.Id))
        .Select(s => new SaleSettlement { SaleId = s.Id, TotalAmount = s.TotalAmount,
            PaidAmount = db.SalePayments.Where(p => p.SaleId == s.Id).Sum(p => (decimal?)p.Amount) ?? 0,
            RefundedAmount = db.SaleRefunds.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.Amount) ?? 0,
            ReturnedAmount = db.SaleReturns.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.TotalAmount) ?? 0 });
}
