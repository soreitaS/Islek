using System.Data;
using Islek.Domain.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Reports;

public enum PeriodResultStatus { Profit, Loss, BreakEven }
public sealed record ExpenseCategoryTotal(ExpenseCategory Category, decimal Amount, int Count);
public sealed record ProfitabilityReport(DateOnly? From, DateOnly? To, SalesReportAmounts Sales,
    decimal BusinessExpenseAmount, int BusinessExpenseCount, decimal PosCommissionAmount, int PosCommissionCount,
    List<ExpenseCategoryTotal> ExpenseCategories, decimal PurchaseReturnAdjustment = 0)
{
    public decimal TotalExpenses => BusinessExpenseAmount + PosCommissionAmount;
    public decimal PeriodResult => Sales.GrossProfit + PurchaseReturnAdjustment - TotalExpenses;
    public decimal? PeriodResultMarginPercent => Sales.NetSales > 0
        ? decimal.Round(PeriodResult / Sales.NetSales * 100, 2, MidpointRounding.AwayFromZero) : null;
    public PeriodResultStatus Status => PeriodResult > 0 ? PeriodResultStatus.Profit : PeriodResult < 0 ? PeriodResultStatus.Loss : PeriodResultStatus.BreakEven;
}

public sealed class ProfitabilityQuery(IslekDbContext db)
{
    public async Task<ProfitabilityReport> ReadAsync(DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        if (from > to || from < new DateOnly(2000, 1, 1) || from > new DateOnly(2100, 12, 31) || to < new DateOnly(2000, 1, 1) || to > new DateOnly(2100, 12, 31))
            throw new ArgumentException("Tarih aralığı geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sales = await new SalesReportQuery(db).ReadTotalsAsync(from, to, ct);
        var categories = await db.BusinessExpenses.AsNoTracking()
            .Where(x => (!from.HasValue || x.OperationDate >= from.Value) && (!to.HasValue || x.OperationDate <= to.Value))
            .GroupBy(x => x.Category).OrderBy(g => g.Key).Select(g => new ExpenseCategoryTotal(g.Key, g.Sum(x => x.Amount), g.Count())).ToListAsync(ct);
        var commissions = await db.PosCommissionExpenses.AsNoTracking()
            .Where(x => (!from.HasValue || x.OperationDate >= from.Value) && (!to.HasValue || x.OperationDate <= to.Value))
            .GroupBy(x => 1).Select(g => new { Amount = g.Sum(x => x.Amount), Count = g.Count() }).SingleOrDefaultAsync(ct);
        var purchaseReturnAdjustment = await db.PurchaseReturns.AsNoTracking()
            .Where(x => (!from.HasValue || x.OperationDate >= from.Value) && (!to.HasValue || x.OperationDate <= to.Value))
            .SumAsync(x => (decimal?)(x.NetAmount - x.NetCost), ct) ?? 0;
        await transaction.CommitAsync(ct);
        return new(from, to, sales, categories.Sum(x => x.Amount), categories.Sum(x => x.Count), commissions?.Amount ?? 0, commissions?.Count ?? 0, categories, purchaseReturnAdjustment);
    }
}
