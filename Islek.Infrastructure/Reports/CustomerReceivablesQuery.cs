using System.Data;
using Islek.Domain.Parties;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Reports;

public enum CustomerAgingFilter { All, NotDue, DueToday, Overdue, Overdue1To30, Overdue31To60, Overdue61To90, OverdueOver90, Unscheduled }
public enum CustomerAgingView { OpenReceivables, OtherBalances }
public enum CustomerAgingSort { OverdueAmount, Receivable, Code, Name }

public sealed class CustomerAgingEntry
{
    public Guid CustomerId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsActive { get; init; }
    public decimal Receivable { get; init; }
    public decimal CustomerCredit { get; init; }
    public decimal SupplierPayable { get; init; }
    public decimal SupplierReceivable { get; init; }
    public decimal NotDue { get; init; }
    public decimal DueToday { get; init; }
    public decimal Overdue1To30 { get; init; }
    public decimal Overdue31To60 { get; init; }
    public decimal Overdue61To90 { get; init; }
    public decimal OverdueOver90 { get; init; }
    public decimal Unscheduled { get; init; }
}

public sealed record CustomerAgingTotals(int CustomerCount, decimal Receivable, decimal CustomerCredit,
    decimal SupplierPayable, decimal SupplierReceivable, decimal NotDue, decimal DueToday, decimal Overdue1To30,
    decimal Overdue31To60, decimal Overdue61To90, decimal OverdueOver90, decimal Unscheduled);
public sealed record CustomerAgingPage(DateOnly Today, string TimeZone, DateTimeOffset RequestedAtUtc,
    string? Search, CustomerAgingView View, CustomerAgingFilter Filter, CustomerAgingSort Sort, bool Descending,
    CustomerAgingTotals Totals, int TotalCount, int Offset, int Limit, bool HasMore, List<CustomerAgingEntry> Entries);

/// <summary>Current posted balances, with document-level clamping and one database snapshot.</summary>
public sealed class CustomerReceivablesQuery(IslekDbContext db, TimeProvider clock)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public async Task<CustomerAgingPage> ReadAsync(string? search = null, CustomerAgingFilter filter = CustomerAgingFilter.All,
        CustomerAgingView view = CustomerAgingView.OpenReceivables, CustomerAgingSort sort = CustomerAgingSort.OverdueAmount,
        bool descending = true, int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (search?.Length > 200 || !Enum.IsDefined(filter) || !Enum.IsDefined(view) || !Enum.IsDefined(sort) ||
            offset < 0 || limit is < 1 or > 100 || (view == CustomerAgingView.OtherBalances && filter != CustomerAgingFilter.All))
            throw new ArgumentException("Arama, görünüm, gecikme filtresi, sıralama veya sayfalama geçersiz.");
        var requested = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(requested, Zone).DateTime);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);

        var rows = CustomerRows(today, search);
        rows = view == CustomerAgingView.OpenReceivables ? rows.Where(x => x.Receivable > 0)
            : rows.Where(x => x.Receivable == 0 && (x.CustomerCredit > 0 || x.SupplierPayable > 0 || x.SupplierReceivable > 0));
        rows = filter switch {
            CustomerAgingFilter.NotDue => rows.Where(x => x.NotDue > 0),
            CustomerAgingFilter.DueToday => rows.Where(x => x.DueToday > 0),
            CustomerAgingFilter.Overdue => rows.Where(x => x.Overdue1To30 + x.Overdue31To60 + x.Overdue61To90 + x.OverdueOver90 > 0),
            CustomerAgingFilter.Overdue1To30 => rows.Where(x => x.Overdue1To30 > 0),
            CustomerAgingFilter.Overdue31To60 => rows.Where(x => x.Overdue31To60 > 0),
            CustomerAgingFilter.Overdue61To90 => rows.Where(x => x.Overdue61To90 > 0),
            CustomerAgingFilter.OverdueOver90 => rows.Where(x => x.OverdueOver90 > 0),
            CustomerAgingFilter.Unscheduled => rows.Where(x => x.Unscheduled > 0),
            _ => rows
        };
        var totals = await rows.GroupBy(x => 1).Select(g => new CustomerAgingTotals(g.Count(), g.Sum(x => x.Receivable),
            g.Sum(x => x.CustomerCredit), g.Sum(x => x.SupplierPayable), g.Sum(x => x.SupplierReceivable),
            g.Sum(x => x.NotDue), g.Sum(x => x.DueToday), g.Sum(x => x.Overdue1To30), g.Sum(x => x.Overdue31To60),
            g.Sum(x => x.Overdue61To90), g.Sum(x => x.OverdueOver90), g.Sum(x => x.Unscheduled))).SingleOrDefaultAsync(ct)
            ?? new CustomerAgingTotals(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        IOrderedQueryable<CustomerAgingEntry> ordered = sort switch {
            CustomerAgingSort.Code => descending ? rows.OrderByDescending(x => x.Code) : rows.OrderBy(x => x.Code),
            CustomerAgingSort.Name => descending ? rows.OrderByDescending(x => x.Name) : rows.OrderBy(x => x.Name),
            CustomerAgingSort.Receivable => descending ? rows.OrderByDescending(x => x.Receivable) : rows.OrderBy(x => x.Receivable),
            _ => descending ? rows.OrderByDescending(x => x.Overdue1To30 + x.Overdue31To60 + x.Overdue61To90 + x.OverdueOver90)
                : rows.OrderBy(x => x.Overdue1To30 + x.Overdue31To60 + x.Overdue61To90 + x.OverdueOver90)
        };
        var entries = await ordered.ThenBy(x => x.Code).ThenBy(x => x.CustomerId).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(today, Zone.Id, requested, search, view, filter, sort, descending, totals, totals.CustomerCount,
            offset, limit, (long)offset + entries.Count < totals.CustomerCount, entries);
    }

    internal IQueryable<CustomerAgingEntry> CustomerRows(DateOnly today, string? search = null)
    {
        var day30 = today.AddDays(-30); var day60 = today.AddDays(-60); var day90 = today.AddDays(-90);
        var sales = db.Sales.Select(s => new Exposure {
            PartyId = s.CustomerId, CustomerSide = true,
            DueDate = db.SaleDueDateChanges.Any(c => c.SaleId == s.Id)
                ? db.SaleDueDateChanges.Where(c => c.SaleId == s.Id).OrderByDescending(c => c.Revision).Select(c => c.DueDate).FirstOrDefault() : s.DueDate,
            Balance = s.TotalAmount - (db.SaleReturns.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.TotalAmount) ?? 0)
                - (db.SalePayments.Where(p => p.SaleId == s.Id).Sum(p => (decimal?)p.Amount) ?? 0)
                + (db.SaleRefunds.Where(r => r.SaleId == s.Id).Sum(r => (decimal?)r.Amount) ?? 0)
        });
        var openings = db.PartyOpeningBalances.Where(o => o.Revision == 1).Select(o => new Exposure {
            PartyId = o.PartyId, CustomerSide = o.Side == PartyBalanceSide.Customer, DueDate = null,
            Balance = db.PartyOpeningBalances.Where(r => r.PartyId == o.PartyId && r.Side == o.Side)
                .OrderByDescending(r => r.Revision).Select(r => r.Balance).First()
                - (o.Side == PartyBalanceSide.Customer
                    ? db.CollectionAllocations.Where(a => a.OpeningBalanceId == o.Id).Sum(a => (decimal?)a.Amount) ?? 0 : 0)
        });
        var receipts = db.GoodsReceipts.Select(r => new Exposure {
            PartyId = r.SupplierId, CustomerSide = false, DueDate = null,
            Balance = r.TotalAmount - (db.PurchaseReturns.Where(p => p.ReceiptId == r.Id).Sum(p => (decimal?)p.TotalAmount) ?? 0)
                - (db.SupplierPayments.Where(p => p.ReceiptId == r.Id).Sum(p => (decimal?)p.Amount) ?? 0)
                + (db.SupplierRefunds.Where(p => p.ReceiptId == r.Id).Sum(p => (decimal?)p.Amount) ?? 0)
        });
        var balances = sales.Concat(openings).Concat(receipts).GroupBy(x => x.PartyId).Select(g => new {
            PartyId = g.Key,
            Receivable = g.Sum(x => x.CustomerSide ? Math.Max(0, x.Balance) : 0),
            Credit = g.Sum(x => x.CustomerSide ? Math.Max(0, -x.Balance) : 0),
            Payable = g.Sum(x => !x.CustomerSide ? Math.Max(0, x.Balance) : 0),
            SupplierCredit = g.Sum(x => !x.CustomerSide ? Math.Max(0, -x.Balance) : 0),
            NotDue = g.Sum(x => x.CustomerSide && x.DueDate > today ? Math.Max(0, x.Balance) : 0),
            DueToday = g.Sum(x => x.CustomerSide && x.DueDate == today ? Math.Max(0, x.Balance) : 0),
            D30 = g.Sum(x => x.CustomerSide && x.DueDate < today && x.DueDate >= day30 ? Math.Max(0, x.Balance) : 0),
            D60 = g.Sum(x => x.CustomerSide && x.DueDate < day30 && x.DueDate >= day60 ? Math.Max(0, x.Balance) : 0),
            D90 = g.Sum(x => x.CustomerSide && x.DueDate < day60 && x.DueDate >= day90 ? Math.Max(0, x.Balance) : 0),
            Older = g.Sum(x => x.CustomerSide && x.DueDate < day90 ? Math.Max(0, x.Balance) : 0),
            Unscheduled = g.Sum(x => x.CustomerSide && x.DueDate == null ? Math.Max(0, x.Balance) : 0)
        });
        var customers = db.Parties.AsNoTracking().Where(p => p.IsCustomer);
        if (search is not null)
        {
            // Literal substring search: Contains escapes LIKE wildcards. Fold Turkish I explicitly in both operands.
            var term = search.Replace('İ', 'I').Replace('ı', 'i').ToLowerInvariant();
            customers = customers.Where(p => p.Code.Replace("İ", "I").Replace("ı", "i")
                    .Replace("Ç", "ç").Replace("Ğ", "ğ").Replace("Ö", "ö").Replace("Ş", "ş").Replace("Ü", "ü").ToLower().Contains(term)
                || p.Name.Replace("İ", "I").Replace("ı", "i")
                    .Replace("Ç", "ç").Replace("Ğ", "ğ").Replace("Ö", "ö").Replace("Ş", "ş").Replace("Ü", "ü").ToLower().Contains(term));
        }
        var rows = from p in customers join b in balances on p.Id equals b.PartyId
            select new CustomerAgingEntry {
                CustomerId = p.Id, Code = p.Code, Name = p.Name, IsActive = p.IsActive,
                Receivable = b.Receivable, CustomerCredit = b.Credit, SupplierPayable = b.Payable, SupplierReceivable = b.SupplierCredit,
                NotDue = b.NotDue, DueToday = b.DueToday, Overdue1To30 = b.D30, Overdue31To60 = b.D60,
                Overdue61To90 = b.D90, OverdueOver90 = b.Older, Unscheduled = b.Unscheduled
            };
        return rows;
    }

    private sealed class Exposure
    {
        public Guid PartyId { get; init; }
        public bool CustomerSide { get; init; }
        public DateOnly? DueDate { get; init; }
        public decimal Balance { get; init; }
    }
}
