namespace Islek.Web.Models;

public class CustomerAgingAmounts
{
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
public sealed class CustomerAgingCustomer : CustomerAgingAmounts
{
    public Guid CustomerId { get; init; }
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsActive { get; init; }
}
public sealed class CustomerAgingTotalsInfo : CustomerAgingAmounts
{
    public int CustomerCount { get; init; }
}
public sealed record CustomerAgingPageInfo(DateOnly Today, string TimeZone, DateTimeOffset RequestedAtUtc,
    string? Search, string View, string Filter, string Sort, bool Descending, CustomerAgingTotalsInfo Totals,
    int TotalCount, int Offset, int Limit, bool HasMore, List<CustomerAgingCustomer> Entries);
public sealed record CustomerAgingItemInfo(Guid Id, string Kind, string Number, DateOnly OperationDate,
    DateOnly? DueDate, int Revision, decimal Amount, decimal ReturnedAmount, decimal PaidAmount,
    decimal RefundedAmount, decimal RemainingAmount, string Status, int? DaysOverdue);
public sealed record CustomerAgingDetailInfo(DateOnly Today, string TimeZone, DateTimeOffset RequestedAtUtc,
    CustomerAgingCustomer Customer, int TotalCount, decimal OpenAmount, int Offset, int Limit, bool HasMore,
    List<CustomerAgingItemInfo> Entries);

public static class CustomerAgingText
{
    public static readonly IReadOnlyDictionary<string, string> Filters = new Dictionary<string, string> {
        ["All"] = "Tüm vade grupları", ["NotDue"] = "Vadesi gelmemiş", ["DueToday"] = "Bugün vadeli",
        ["Overdue"] = "Tüm gecikenler", ["Overdue1To30"] = "1–30 gün", ["Overdue31To60"] = "31–60 gün",
        ["Overdue61To90"] = "61–90 gün", ["OverdueOver90"] = "91 gün ve üzeri", ["Unscheduled"] = "Vadesiz"
    };
    public static decimal Overdue(CustomerAgingAmounts x) => x.Overdue1To30 + x.Overdue31To60 + x.Overdue61To90 + x.OverdueOver90;
    public static (string Label, decimal Amount)[] Buckets(CustomerAgingAmounts x) => [
        ("Vadesi gelmemiş", x.NotDue), ("Bugün vadeli", x.DueToday), ("1–30 gün", x.Overdue1To30),
        ("31–60 gün", x.Overdue31To60), ("61–90 gün", x.Overdue61To90), ("91 gün ve üzeri", x.OverdueOver90), ("Vadesiz", x.Unscheduled)
    ];
}
