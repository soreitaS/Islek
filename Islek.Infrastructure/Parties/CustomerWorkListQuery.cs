using System.Data;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Parties;

public enum CustomerWorkFilter { AllOpen, TodayCalls, OverdueFollowUps, OverduePromises, CompletedFollowUps }
// Numeric order is the business precedence used by the open work list.
public enum CustomerWorkPriority { OverduePromise, OverdueFollowUp, PromiseDueToday, FollowUpDueToday, Upcoming, PromiseFulfilled }
public sealed record WorkListCounts(int OpenItems, int TodayCalls, int OverdueFollowUps, int OverduePromises, int CompletedFollowUps);
public sealed record CustomerWorkList(DateOnly Today, string TimeZone, DateTimeOffset RequestedAtUtc,
    string PromisePaymentEvaluation, CustomerWorkFilter Filter, string? Search, WorkListCounts Counts,
    int TotalCount, int CustomerCount, int Offset, int Limit, bool HasMore, List<CustomerWorkListEntry> Entries);

public sealed class CustomerWorkListEntry
{
    public Guid Id { get; init; }
    public string Kind { get; init; } = "";
    public Guid CustomerId { get; init; }
    public string CustomerCode { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public bool IsActive { get; init; }
    public int WorkVersion { get; init; }
    public int Revision { get; init; }
    public DateOnly DueOn { get; init; }
    public FollowUpAction? Action { get; init; }
    public string Description { get; init; } = "";
    public Guid? ContactId { get; init; }
    public Guid? RelatedPromiseId { get; init; }
    public decimal? PromiseAmount { get; init; }
    internal decimal NetCollected { get; init; }
    public PromisePaymentProgress? PaymentProgress { get; internal set; }
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public Guid? CompletedByUserId { get; init; }
    public FollowUpOutcome? CompletionOutcome { get; init; }
    public string? CompletionNote { get; init; }
    public DateTimeOffset? LastContactAtUtc { get; init; }
    public decimal Receivable { get; init; }
    public decimal OverdueReceivable { get; init; }
    public CustomerWorkPriority? PriorityReason { get; init; }
    public decimal CustomerCredit { get; init; }
    public decimal SupplierPayable { get; init; }
    public decimal SupplierReceivable { get; init; }
}

/// <summary>One row per follow-up or active promise; customer balances must not be summed across work items.</summary>
public sealed class CustomerWorkListQuery(IslekDbContext db, TimeProvider clock)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    public async Task<CustomerWorkList> ReadAsync(Guid actor, CustomerWorkFilter filter = CustomerWorkFilter.AllOpen,
        string? search = null, int offset = 0, int limit = 25, CancellationToken ct = default)
    {
        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (!Enum.IsDefined(filter) || search?.Length > 200 || offset < 0 || limit is < 1 or > 100)
            throw new ArgumentException("Çalışma listesi filtresi, arama veya sayfalama geçersiz.");
        var requested = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(requested, Zone).DateTime);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (db.CurrentTenantId is null || !await db.Memberships.AnyAsync(x => x.UserId == actor && x.IsActive && x.Role == MembershipRole.Owner, ct))
            throw new SaleAccessDeniedException();

        var follows = db.CustomerFollowUps.AsNoTracking().Select(f => new Item {
            Id = f.Id, Kind = "FollowUp", CustomerId = f.CustomerId, Revision = f.Revision, DueOn = f.FollowUpOn,
            Action = f.Action, Description = f.Instruction, ContactId = f.ContactId, RelatedPromiseId = f.PromiseId,
            PromiseAmount = null, NetCollected = 0, CompletedAtUtc = f.CompletedAtUtc, CompletedByUserId = f.CompletedByUserId,
            CompletionOutcome = f.CompletionOutcome, CompletionNote = f.CompletionNote
        });
        var promises = from h in db.CustomerPaymentPromises.AsNoTracking().Where(x => x.CurrentStatus == PromiseStatus.Active)
            join r in db.CustomerPromiseRevisions.AsNoTracking() on new { Id = h.Id, Revision = h.CurrentRevision }
                equals new { Id = r.PromiseId, r.Revision }
            join payment in new CustomerPromisePayments(db).Active(today) on h.Id equals payment.PromiseId
            select new Item {
                Id = h.Id, Kind = "Promise", CustomerId = h.CustomerId, Revision = r.Revision, DueOn = r.PromisedFor,
                Action = null, Description = r.Reason, ContactId = r.ContactId, RelatedPromiseId = null,
                PromiseAmount = r.Amount, NetCollected = payment.NetCollected, CompletedAtUtc = null,
                CompletedByUserId = null, CompletionOutcome = null, CompletionNote = null
            };
        var customers = db.Parties.AsNoTracking().Where(x => x.IsCustomer && !x.IsGeneralCustomer);
        if (search is not null)
        {
            var term = search.Replace('İ', 'I').Replace('ı', 'i').ToLowerInvariant();
            customers = customers.Where(p => p.Code.Replace("İ", "I").Replace("ı", "i")
                    .Replace("Ç", "ç").Replace("Ğ", "ğ").Replace("Ö", "ö").Replace("Ş", "ş").Replace("Ü", "ü").ToLower().Contains(term)
                || p.Name.Replace("İ", "I").Replace("ı", "i")
                    .Replace("Ç", "ç").Replace("Ğ", "ğ").Replace("Ö", "ö").Replace("Ş", "ş").Replace("Ü", "ü").ToLower().Contains(term));
        }
        var scope = from item in follows.Concat(promises) join customer in customers on item.CustomerId equals customer.Id
            select item;
        var counts = await scope.GroupBy(x => 1).Select(g => new WorkListCounts(
            g.Count(x => x.CompletedAtUtc == null),
            g.Count(x => x.Kind == "FollowUp" && x.CompletedAtUtc == null && x.Action == FollowUpAction.Call && x.DueOn == today),
            g.Count(x => x.Kind == "FollowUp" && x.CompletedAtUtc == null && x.DueOn < today),
            g.Count(x => x.Kind == "Promise" && x.DueOn < today && x.NetCollected < x.PromiseAmount),
            g.Count(x => x.CompletedAtUtc != null))).SingleOrDefaultAsync(ct) ?? new WorkListCounts(0, 0, 0, 0, 0);
        var selected = filter switch {
            CustomerWorkFilter.TodayCalls => scope.Where(x => x.Kind == "FollowUp" && x.CompletedAtUtc == null && x.Action == FollowUpAction.Call && x.DueOn == today),
            CustomerWorkFilter.OverdueFollowUps => scope.Where(x => x.Kind == "FollowUp" && x.CompletedAtUtc == null && x.DueOn < today),
            CustomerWorkFilter.OverduePromises => scope.Where(x => x.Kind == "Promise" && x.DueOn < today && x.NetCollected < x.PromiseAmount),
            CustomerWorkFilter.CompletedFollowUps => scope.Where(x => x.CompletedAtUtc != null),
            _ => scope.Where(x => x.CompletedAtUtc == null)
        };
        var count = await selected.CountAsync(ct);
        var customerCount = await selected.Select(x => x.CustomerId).Distinct().CountAsync(ct);
        var balances = new CustomerReceivablesQuery(db, clock).CustomerRows(today);
        var rows = from item in selected join customer in customers on item.CustomerId equals customer.Id
            join work in db.CustomerWorkStates.AsNoTracking() on item.CustomerId equals work.CustomerId into workJoin
            from work in workJoin.DefaultIfEmpty()
            join balance in balances on item.CustomerId equals balance.CustomerId into balanceJoin
            from balance in balanceJoin.DefaultIfEmpty()
            select new CustomerWorkListEntry {
                Id = item.Id, Kind = item.Kind, CustomerId = item.CustomerId, CustomerCode = customer.Code, CustomerName = customer.Name,
                IsActive = customer.IsActive, WorkVersion = work == null ? 0 : work.Revision,
                Revision = item.Revision, DueOn = item.DueOn, Action = item.Action, Description = item.Description,
                ContactId = item.ContactId, RelatedPromiseId = item.RelatedPromiseId, PromiseAmount = item.PromiseAmount,
                NetCollected = item.NetCollected,
                CompletedAtUtc = item.CompletedAtUtc, CompletedByUserId = item.CompletedByUserId,
                CompletionOutcome = item.CompletionOutcome, CompletionNote = item.CompletionNote,
                LastContactAtUtc = db.CustomerContacts.Where(c => c.CustomerId == item.CustomerId).Select(c => (DateTimeOffset?)c.ContactedAtUtc).Max(),
                Receivable = (decimal?)balance.Receivable ?? 0, CustomerCredit = (decimal?)balance.CustomerCredit ?? 0,
                SupplierPayable = (decimal?)balance.SupplierPayable ?? 0, SupplierReceivable = (decimal?)balance.SupplierReceivable ?? 0,
                OverdueReceivable = ((decimal?)balance.Overdue1To30 ?? 0) + ((decimal?)balance.Overdue31To60 ?? 0)
                    + ((decimal?)balance.Overdue61To90 ?? 0) + ((decimal?)balance.OverdueOver90 ?? 0),
                PriorityReason = item.CompletedAtUtc != null ? null
                    : item.Kind == "Promise" && item.NetCollected >= item.PromiseAmount ? CustomerWorkPriority.PromiseFulfilled
                    : item.DueOn < today ? (item.Kind == "Promise" ? CustomerWorkPriority.OverduePromise : CustomerWorkPriority.OverdueFollowUp)
                    : item.DueOn == today ? (item.Kind == "Promise" ? CustomerWorkPriority.PromiseDueToday : CustomerWorkPriority.FollowUpDueToday)
                    : CustomerWorkPriority.Upcoming
            };
        var ordered = filter == CustomerWorkFilter.CompletedFollowUps ? rows.OrderByDescending(x => x.CompletedAtUtc)
            : rows.OrderBy(x => x.PriorityReason)
                .ThenBy(x => x.DueOn)
                .ThenByDescending(x => x.OverdueReceivable)
                .ThenByDescending(x => x.Receivable)
                .ThenByDescending(x => x.PromiseAmount ?? 0);
        var entries = await ordered.ThenBy(x => x.CustomerCode).ThenBy(x => x.CustomerId).ThenBy(x => x.Kind).ThenBy(x => x.Id)
            .Skip(offset).Take(limit).ToListAsync(ct);
        foreach (var entry in entries)
            if (entry.PromiseAmount is { } amount)
                entry.PaymentProgress = PromisePaymentProgress.Calculate(amount, entry.NetCollected, entry.DueOn, today);
        await tx.CommitAsync(ct);
        return new(today, Zone.Id, requested, "NetDebtCollectionsSinceFirstContact", filter, search, counts, count, customerCount,
            offset, limit, (long)offset + entries.Count < count, entries);
    }

    private sealed class Item
    {
        public Guid Id { get; init; }
        public string Kind { get; init; } = "";
        public Guid CustomerId { get; init; }
        public int Revision { get; init; }
        public DateOnly DueOn { get; init; }
        public FollowUpAction? Action { get; init; }
        public string Description { get; init; } = "";
        public Guid? ContactId { get; init; }
        public Guid? RelatedPromiseId { get; init; }
        public decimal? PromiseAmount { get; init; }
        public decimal NetCollected { get; init; }
        public DateTimeOffset? CompletedAtUtc { get; init; }
        public Guid? CompletedByUserId { get; init; }
        public FollowUpOutcome? CompletionOutcome { get; init; }
        public string? CompletionNote { get; init; }
    }
}
