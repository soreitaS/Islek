using Islek.Domain.Purchasing;

namespace Islek.Domain.Finance;

public sealed class CashCount : PostedEntity
{
    public Guid AccountId { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Revision { get; private set; }
    public decimal ExpectedAmount { get; private set; }
    public decimal CountedAmount { get; private set; }
    public decimal Difference { get; private set; }
    public string? Reason { get; private set; }
    public string MovementRevision { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    private CashCount() { }

    public CashCount(Guid id, FinancialAccount account, DateOnly date, int revision, decimal expected, decimal counted,
        string? reason, string movementRevision, string hash, Guid userId, string userName)
    {
        if (account.Kind != FinancialAccountKind.Cash || date < account.OpeningDate || date > new DateOnly(2100, 12, 31) || revision < 1)
            throw new ArgumentException("Nakit kasa ve geçerli sayım tarihi gereklidir.");
        if (counted is < 0 or > 1000000000 || decimal.Round(counted, 2) != counted)
            throw new ArgumentException("Sayılan nakit 0–1.000.000.000 TL arasında ve en fazla iki ondalıklı olmalıdır.");
        if (expected != counted && string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Kasa farkı için açıklama gereklidir.");
        Id = RequireId(id); TenantId = account.TenantId; AccountId = account.Id; OperationDate = date; Revision = revision;
        ExpectedAmount = expected; CountedAmount = counted; Difference = counted - expected;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : RequireText(reason, 500);
        MovementRevision = RequireText(movementRevision, 64); RequestHash = RequireText(hash, 64);
        CreatedByUserId = RequireId(userId); CreatedByName = RequireText(userName, 200);
    }
}

public sealed class CashCountOutboxEvent : PostedEntity
{
    public Guid CashCountId { get; private set; }
    public string EventType { get; private set; } = "CashCountRecorded.v1";
    private CashCountOutboxEvent() { }
    public CashCountOutboxEvent(CashCount count) { Id = Guid.NewGuid(); TenantId = count.TenantId; CashCountId = count.Id; }
}
