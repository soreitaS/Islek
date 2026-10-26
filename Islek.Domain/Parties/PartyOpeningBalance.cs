using Islek.Domain.Purchasing;

namespace Islek.Domain.Parties;

public enum PartyBalanceSide { Customer, Supplier }

public sealed class PartyOpeningBalance : PostedEntity
{
    public Guid PartyId { get; private set; }
    public PartyBalanceSide Side { get; private set; }
    // Customer: positive customer owes us; Supplier: positive we owe supplier.
    public decimal Balance { get; private set; }
    public decimal MovementAmount { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Revision { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    private PartyOpeningBalance() { }
    public PartyOpeningBalance(Guid id, Party party, PartyBalanceSide side, decimal balance, decimal previousBalance,
        DateOnly date, int revision, int sequence, string reason, string hash, Guid actor, string name)
    {
        if (!Enum.IsDefined(side) || party.IsGeneralCustomer || !party.IsActive || (side == PartyBalanceSide.Customer ? !party.IsCustomer : !party.IsSupplier))
            throw new ArgumentException("Bu cari için seçilen devir türü kullanılamaz.");
        if (balance is < -1000000000 or > 1000000000 || decimal.Round(balance, 2) != balance || balance == previousBalance)
            throw new ArgumentException("Devir bakiyesi farklı bir tutar, en fazla iki ondalıklı ve ±1.000.000.000 TL arasında olmalıdır.");
        if (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31) || revision < 1 || sequence < 1) throw new ArgumentException("Devir tarihi veya sürümü geçersiz.");
        Id = RequireId(id); TenantId = party.TenantId; PartyId = party.Id; Side = side; Balance = balance;
        MovementAmount = (balance - previousBalance) * (side == PartyBalanceSide.Customer ? 1 : -1);
        OperationDate = date; Revision = revision; Year = date.Year; Sequence = sequence; Number = $"DV-{Year}-{sequence:D6}";
        Reason = RequireText(reason, 500); RequestHash = RequireText(hash, 64); CreatedByUserId = RequireId(actor); CreatedByName = RequireText(name, 200);
    }
}
public sealed class PartyOpeningOutboxEvent : PostedEntity
{
    public Guid OpeningBalanceId { get; private set; }
    public string EventType { get; private set; } = "PartyOpeningBalanceRecorded.v1";
    private PartyOpeningOutboxEvent() { }
    public PartyOpeningOutboxEvent(PartyOpeningBalance entry) { Id = Guid.NewGuid(); TenantId = entry.TenantId; OpeningBalanceId = entry.Id; }
}
