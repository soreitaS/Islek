namespace Islek.Web.Models;

public sealed record ReceivableBucket(int Count, decimal Amount);
public sealed record ReceivablesSummary(int Count, decimal Amount, ReceivableBucket Overdue, ReceivableBucket DueToday,
    ReceivableBucket Upcoming, ReceivableBucket Future, ReceivableBucket Unscheduled);
public sealed record SaleReceivable(Guid SaleId, string Number, string CustomerCode, string CustomerName,
    DateOnly OperationDate, DateOnly? DueDate, decimal RemainingAmount, string Status, int? DaysUntilDue);
public sealed record SaleReceivables(DateOnly Today, DateOnly UpcomingThrough, string Filter, ReceivablesSummary Summary,
    int TotalCount, decimal SelectedAmount, int Offset, int Limit, bool HasMore, List<SaleReceivable> Entries);
