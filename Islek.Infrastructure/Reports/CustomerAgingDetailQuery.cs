using System.Data;
using Islek.Domain.Parties;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Reports;

public sealed record CustomerAgingOpenItem(Guid Id, string Kind, string Number, DateOnly OperationDate,
    DateOnly? DueDate, int Revision, decimal Amount, decimal ReturnedAmount, decimal PaidAmount,
    decimal RefundedAmount, decimal RemainingAmount, string Status, int? DaysOverdue);
public sealed record CustomerAgingDetail(DateOnly Today, string TimeZone, DateTimeOffset RequestedAtUtc,
    CustomerAgingEntry Customer, int TotalCount, decimal OpenAmount, int Offset, int Limit, bool HasMore,
    List<CustomerAgingOpenItem> Entries);

public sealed class CustomerAgingDetailQuery(IslekDbContext db, TimeProvider clock)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    public async Task<CustomerAgingDetail?> ReadAsync(Guid customerId, int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (customerId == Guid.Empty || offset < 0 || limit is < 1 or > 100)
            throw new ArgumentException("Müşteri veya sayfalama geçersiz.");
        var requested = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(requested, Zone).DateTime);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == customerId && x.IsCustomer, ct);
        if (party is null) return null;
        var customer = await new CustomerReceivablesQuery(db, clock).CustomerRows(today)
            .SingleOrDefaultAsync(x => x.CustomerId == customerId, ct)
            ?? new CustomerAgingEntry { CustomerId = party.Id, Code = party.Code, Name = party.Name, IsActive = party.IsActive };
        var sales = db.Sales.Where(s => s.CustomerId == customerId).Select(s => new Item {
            Id = s.Id, Kind = "Sale", Number = s.Number, OperationDate = s.OperationDate,
            DueDate = db.SaleDueDateChanges.Any(c => c.SaleId == s.Id)
                ? db.SaleDueDateChanges.Where(c => c.SaleId == s.Id).OrderByDescending(c => c.Revision).Select(c => c.DueDate).FirstOrDefault() : s.DueDate,
            Revision = db.SaleDueDateChanges.Where(c => c.SaleId == s.Id).Select(c => (int?)c.Revision).Max() ?? 0,
            Amount = s.TotalAmount,
            Returned = db.SaleReturns.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.TotalAmount) ?? 0,
            Paid = db.SalePayments.Where(p => p.SaleId == s.Id).Sum(p => (decimal?)p.Amount) ?? 0,
            Refunded = db.SaleRefunds.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.Amount) ?? 0
        });
        var openings = db.PartyOpeningBalances.Where(o => o.PartyId == customerId && o.Side == PartyBalanceSide.Customer && o.Revision == 1)
            .Select(o => new Item {
                Id = o.Id, Kind = "Opening", Number = o.Number, OperationDate = o.OperationDate, DueDate = null,
                Revision = db.PartyOpeningBalances.Where(r => r.PartyId == customerId && r.Side == PartyBalanceSide.Customer).Max(r => r.Revision),
                Amount = db.PartyOpeningBalances.Where(r => r.PartyId == customerId && r.Side == PartyBalanceSide.Customer)
                    .OrderByDescending(r => r.Revision).Select(r => r.Balance).First(),
                Paid = db.CollectionAllocations.Where(a => a.OpeningBalanceId == o.Id).Sum(a => (decimal?)a.Amount) ?? 0,
                Returned = 0, Refunded = 0
            });
        var open = sales.Concat(openings).Where(x => x.Amount - x.Returned - x.Paid + x.Refunded > 0);
        var stats = await open.GroupBy(x => 1).Select(g => new { Count = g.Count(), Amount = g.Sum(x => x.Amount - x.Returned - x.Paid + x.Refunded) }).SingleOrDefaultAsync(ct);
        var items = await open.OrderBy(x => x.DueDate == null).ThenBy(x => x.DueDate).ThenBy(x => x.Number).ThenBy(x => x.Id)
            .Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(today, Zone.Id, requested, customer, stats?.Count ?? 0, stats?.Amount ?? 0, offset, limit,
            (long)offset + items.Count < (stats?.Count ?? 0), items.Select(x => new CustomerAgingOpenItem(x.Id, x.Kind, x.Number,
                x.OperationDate, x.DueDate, x.Revision, x.Amount, x.Returned, x.Paid, x.Refunded,
                x.Amount - x.Returned - x.Paid + x.Refunded, Status(x.DueDate, today),
                x.DueDate is { } due ? Math.Max(0, today.DayNumber - due.DayNumber) : null)).ToList());
    }

    private static string Status(DateOnly? due, DateOnly today) => due is null ? "Unscheduled" : due > today ? "NotDue"
        : due == today ? "DueToday" : (today.DayNumber - due.Value.DayNumber) switch {
            <= 30 => "Overdue1To30", <= 60 => "Overdue31To60", <= 90 => "Overdue61To90", _ => "OverdueOver90"
        };
    private sealed class Item
    {
        public Guid Id { get; init; }
        public string Kind { get; init; } = "";
        public string Number { get; init; } = "";
        public DateOnly OperationDate { get; init; }
        public DateOnly? DueDate { get; init; }
        public int Revision { get; init; }
        public decimal Amount { get; init; }
        public decimal Returned { get; init; }
        public decimal Paid { get; init; }
        public decimal Refunded { get; init; }
    }
}
