using Islek.Domain.Common;

namespace Islek.Domain.Parties;

public sealed class CustomerReminderAttempt : TenantEntity
{
    public Guid CustomerId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = "";
    public DateTimeOffset? OpenRequestedAtUtc { get; private set; }
    public DateTimeOffset? UserReportedSentAtUtc { get; private set; }

    private CustomerReminderAttempt() { }

    public CustomerReminderAttempt(Guid tenantId, Guid customerId, Guid attemptId, Guid actor, string name,
        DateTimeOffset at, bool openRequested)
    {
        TenantId = RequireId(tenantId);
        CustomerId = RequireId(customerId);
        Id = RequireId(attemptId);
        CreatedByUserId = RequireId(actor);
        CreatedByName = RequireText(name, 200);
        if (openRequested) OpenRequestedAtUtc = at;
        else UserReportedSentAtUtc = at;
    }

    public void ReportSent(DateTimeOffset at) => UserReportedSentAtUtc ??= at;
}
