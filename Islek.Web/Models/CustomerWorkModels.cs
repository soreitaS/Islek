namespace Islek.Web.Models;

public sealed record CustomerWorkDetailsInfo(Guid CustomerId, DateOnly Today, CustomerAgingCustomer Balance,
    CustomerWorkPromiseInfo? ActivePromise, CustomerWorkFollowUpInfo? OpenFollowUp, int ContactCount,
    int Offset, int Limit, bool HasMore, List<CustomerWorkContactInfo> Contacts)
{
    public int WorkVersion { get; init; }
    public CustomerWorkPaymentProgressInfo? PaymentProgress { get; init; }
    public CustomerWorkCompletedFollowUpInfo? LastCompletedFollowUp { get; init; }
}

public sealed record CustomerWorkPromiseInfo(CustomerWorkPromiseRevisionInfo Current)
{
    public Guid Id { get; init; }
}
public sealed record CustomerWorkPromiseRevisionInfo(decimal Amount, DateOnly PromisedFor)
{
    public int Revision { get; init; }
}
public sealed record CustomerWorkFollowUpInfo(DateOnly FollowUpOn, string Action, string Instruction)
{
    public Guid Id { get; init; }
    public int Revision { get; init; }
    public Guid? ContactId { get; init; }
    public Guid? PromiseId { get; init; }
}
public sealed record CustomerWorkContactInfo(Guid Id, DateTimeOffset ContactedAtUtc, string Channel, string Outcome,
    string Note, string CreatedByName);
public sealed record CustomerWorkPaymentProgressInfo(decimal CoveredAmount, decimal RemainingAmount, string Status, bool IsOverdue);
public sealed record CustomerWorkCompletedFollowUpInfo(DateTimeOffset? CompletedAtUtc, string? CompletionOutcome, string? CompletionNote);
public sealed record CustomerDebtReminderInfo(Guid CustomerId, string CustomerName, string? Phone, decimal Receivable,
    decimal OverdueReceivable, DateTimeOffset PreparedAtUtc, string? Message);
public sealed record CustomerReminderAttemptInfo(Guid Id, string ActorName, DateTimeOffset? OpenRequestedAtUtc,
    DateTimeOffset? UserReportedSentAtUtc, bool CanReportSent, string ProviderDeliveryStatus);
public sealed record CustomerReminderAttemptPageInfo(int TotalCount, int Offset, int Limit, bool HasMore, List<CustomerReminderAttemptInfo> Entries);

public sealed record CustomerWorkListInfo(DateOnly Today, CustomerWorkCountsInfo Counts, int TotalCount, int CustomerCount,
    int Offset, int Limit, bool HasMore, List<CustomerWorkListEntryInfo> Entries);

public sealed record CustomerWorkCountsInfo(int OpenItems, int TodayCalls, int OverdueFollowUps, int OverduePromises, int CompletedFollowUps);

public sealed record CustomerWorkListEntryInfo(Guid Id, string Kind, Guid CustomerId, string CustomerCode, string CustomerName,
    bool IsActive, DateOnly DueOn, string? Action, string Description, decimal? PromiseAmount,
    CustomerWorkPaymentProgressInfo? PaymentProgress, DateTimeOffset? CompletedAtUtc, string? CompletionNote,
    decimal Receivable, decimal OverdueReceivable, string? PriorityReason);
