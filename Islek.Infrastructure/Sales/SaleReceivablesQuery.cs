using System.Data;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sales;

public enum ReceivableDueFilter { All, Overdue, DueToday, Upcoming, Future, Unscheduled }
public enum ReceivableDueStatus { Overdue, DueToday, Upcoming, Future, Unscheduled }
public sealed record ReceivableBucket(int Count, decimal Amount);
public sealed record ReceivablesSummary(int Count, decimal Amount, ReceivableBucket Overdue, ReceivableBucket DueToday,
    ReceivableBucket Upcoming, ReceivableBucket Future, ReceivableBucket Unscheduled);
public sealed record SaleReceivable(Guid SaleId, string Number, Guid CustomerId, string CustomerCode, string CustomerName,
    DateOnly OperationDate, DateOnly? DueDate, decimal RemainingAmount, ReceivableDueStatus Status, int? DaysUntilDue);
public sealed record SaleReceivables(DateOnly Today, DateOnly UpcomingThrough, ReceivableDueFilter Filter, ReceivablesSummary Summary,
    int TotalCount, decimal SelectedAmount, int Offset, int Limit, bool HasMore, List<SaleReceivable> Entries);

public sealed class SaleReceivablesQuery(IslekDbContext db, TimeProvider clock)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    public async Task<SaleReceivables> ReadAsync(ReceivableDueFilter filter = ReceivableDueFilter.All, int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(filter) || offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Vade filtresi veya sayfalama geçersiz.");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zone).DateTime);
        var upcoming = today.AddDays(7);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var open = db.Sales.AsNoTracking().Select(s => new Row {
            SaleId = s.Id, Number = s.Number, CustomerId = s.CustomerId, CustomerCode = s.CustomerCode, CustomerName = s.CustomerName,
            OperationDate = s.OperationDate, DueDate = db.SaleDueDateChanges.Any(c => c.SaleId == s.Id) ? db.SaleDueDateChanges.Where(c => c.SaleId == s.Id).OrderByDescending(c => c.Revision).Select(c => c.DueDate).FirstOrDefault() : s.DueDate,
            Remaining = Math.Max(0, s.TotalAmount - (db.SaleReturns.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.TotalAmount) ?? 0)
                - (db.SalePayments.Where(p => p.SaleId == s.Id).Sum(p => (decimal?)p.Amount) ?? 0)
                + (db.SaleRefunds.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.Amount) ?? 0))
        }).Where(x => x.Remaining > 0);
        var stats = await open.GroupBy(x => 1).Select(g => new {
            Count = g.Count(), Amount = g.Sum(x => x.Remaining),
            OverdueCount = g.Count(x => x.DueDate < today), OverdueAmount = g.Sum(x => x.DueDate < today ? x.Remaining : 0),
            TodayCount = g.Count(x => x.DueDate == today), TodayAmount = g.Sum(x => x.DueDate == today ? x.Remaining : 0),
            UpcomingCount = g.Count(x => x.DueDate > today && x.DueDate <= upcoming), UpcomingAmount = g.Sum(x => x.DueDate > today && x.DueDate <= upcoming ? x.Remaining : 0),
            FutureCount = g.Count(x => x.DueDate > upcoming), FutureAmount = g.Sum(x => x.DueDate > upcoming ? x.Remaining : 0),
            UnscheduledCount = g.Count(x => x.DueDate == null), UnscheduledAmount = g.Sum(x => x.DueDate == null ? x.Remaining : 0)
        }).SingleOrDefaultAsync(ct);
        var selected = filter switch {
            ReceivableDueFilter.Overdue => open.Where(x => x.DueDate < today),
            ReceivableDueFilter.DueToday => open.Where(x => x.DueDate == today),
            ReceivableDueFilter.Upcoming => open.Where(x => x.DueDate > today && x.DueDate <= upcoming),
            ReceivableDueFilter.Future => open.Where(x => x.DueDate > upcoming),
            ReceivableDueFilter.Unscheduled => open.Where(x => x.DueDate == null),
            _ => open
        };
        var count = await selected.CountAsync(ct);
        var amount = await selected.SumAsync(x => (decimal?)x.Remaining, ct) ?? 0;
        var rows = await selected.OrderBy(x => x.DueDate == null).ThenBy(x => x.DueDate).ThenBy(x => x.Number).ThenBy(x => x.SaleId).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct);
        var summary = new ReceivablesSummary(stats?.Count ?? 0, stats?.Amount ?? 0,
            new(stats?.OverdueCount ?? 0, stats?.OverdueAmount ?? 0), new(stats?.TodayCount ?? 0, stats?.TodayAmount ?? 0),
            new(stats?.UpcomingCount ?? 0, stats?.UpcomingAmount ?? 0), new(stats?.FutureCount ?? 0, stats?.FutureAmount ?? 0), new(stats?.UnscheduledCount ?? 0, stats?.UnscheduledAmount ?? 0));
        var entries = rows.Select(x => new SaleReceivable(x.SaleId, x.Number, x.CustomerId, x.CustomerCode, x.CustomerName,
            x.OperationDate, x.DueDate, x.Remaining, x.DueDate is null ? ReceivableDueStatus.Unscheduled : x.DueDate < today ? ReceivableDueStatus.Overdue
                : x.DueDate == today ? ReceivableDueStatus.DueToday : x.DueDate <= upcoming ? ReceivableDueStatus.Upcoming : ReceivableDueStatus.Future,
            x.DueDate.HasValue ? x.DueDate.Value.DayNumber - today.DayNumber : null)).ToList();
        return new(today, upcoming, filter, summary, count, amount, offset, limit, (long)offset + rows.Count < count, entries);
    }
    private sealed class Row
    {
        public Guid SaleId { get; init; }
        public string Number { get; init; } = "";
        public Guid CustomerId { get; init; }
        public string CustomerCode { get; init; } = "";
        public string CustomerName { get; init; } = "";
        public DateOnly OperationDate { get; init; }
        public DateOnly? DueDate { get; init; }
        public decimal Remaining { get; init; }
    }
}
