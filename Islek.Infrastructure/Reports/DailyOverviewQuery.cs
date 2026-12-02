using System.Data;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Reports;

public sealed record DailyOverviewReport(DateOnly Date, DateOnly Today, string TimeZone, DateTimeOffset RequestedAtUtc,
    decimal SalesNetAmount, decimal ReturnsNetAmount, decimal SalesTaxAmount, decimal ReturnsTaxAmount,
    decimal CustomerCollectionAmount, decimal CustomerRefundAmount, decimal SupplierPaymentAmount,
    decimal BusinessExpenseAmount, decimal PosCommissionAmount, decimal SupplierRefundAmount)
{
    public decimal NetSalesAmount => SalesNetAmount - ReturnsNetAmount;
    public decimal SalesIncludingTaxAmount => SalesNetAmount + SalesTaxAmount;
    public decimal ReturnsIncludingTaxAmount => ReturnsNetAmount + ReturnsTaxAmount;
    public decimal NetSalesIncludingTaxAmount => SalesIncludingTaxAmount - ReturnsIncludingTaxAmount;
    public decimal MoneyOutAmount => CustomerRefundAmount + SupplierPaymentAmount + BusinessExpenseAmount + PosCommissionAmount;
    public decimal NetOperatingAccountChangeAmount => CustomerCollectionAmount + SupplierRefundAmount - MoneyOutAmount;
}

public sealed class DailyOverviewQuery(IslekDbContext db, TimeProvider clock)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public async Task<DailyOverviewReport> ReadAsync(DateOnly? date = null, CancellationToken ct = default)
    {
        var requestedAt = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(requestedAt, Zone).DateTime);
        var day = date ?? today;
        if (day < new DateOnly(2000, 1, 1) || day > new DateOnly(2100, 12, 31))
            throw new ArgumentException("Tarih 2000-01-01 ile 2100-12-31 arasında olmalıdır.");

        // All cards must describe the same committed snapshot, even if a payment arrives between sums.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sales = await new SalesReportQuery(db).ReadTotalsAsync(day, day, ct);
        var directPayments = await db.SalePayments.AsNoTracking()
            .Where(x => x.OperationDate == day && x.CollectionId == null)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        // A collection's sale payments and opening allocations are children, not additional money received.
        var collections = await db.CustomerCollections.AsNoTracking().Where(x => x.OperationDate == day)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var refunds = await db.SaleRefunds.AsNoTracking().Where(x => x.OperationDate == day)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var supplierPayments = await db.SupplierPayments.AsNoTracking().Where(x => x.OperationDate == day)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var expenses = await db.BusinessExpenses.AsNoTracking().Where(x => x.OperationDate == day)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        // Transfer principal is internal; its commission expense is the only contribution to money out.
        var commissions = await db.PosCommissionExpenses.AsNoTracking().Where(x => x.OperationDate == day)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var supplierRefunds = await db.SupplierRefunds.AsNoTracking().Where(x => x.OperationDate == day)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        await transaction.CommitAsync(ct);

        return new(day, today, Zone.Id, requestedAt, sales.SalesNetAmount, sales.ReturnsNetAmount,
            sales.SalesTaxAmount, sales.ReturnsTaxAmount, directPayments + collections, refunds,
            supplierPayments, expenses, commissions, supplierRefunds);
    }
}
