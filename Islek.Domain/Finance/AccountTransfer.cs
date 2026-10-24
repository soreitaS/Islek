using Islek.Domain.Purchasing;

namespace Islek.Domain.Finance;

public sealed class AccountTransfer : PostedEntity
{
    public Guid SourceAccountId { get; private set; }
    public string SourceCode { get; private set; } = null!;
    public string SourceName { get; private set; } = null!;
    public Guid TargetAccountId { get; private set; }
    public string TargetCode { get; private set; } = null!;
    public string TargetName { get; private set; } = null!;
    public string CurrencyCode { get; private set; } = "TRY";
    public decimal CommissionAmount { get; private set; }
    public decimal NetAmount => Amount - CommissionAmount;
    public decimal Amount { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    private AccountTransfer() { }
    public AccountTransfer(Guid id, Guid tenant, Guid user, string userName, FinancialAccount source, FinancialAccount target,
        decimal amount, DateOnly date, int sequence, string? description, string hash, decimal commissionAmount = 0)
    {
        Id = RequireId(id); TenantId = RequireId(tenant); CreatedByUserId = RequireId(user); CreatedByName = RequireText(userName, 200);
        if (source.TenantId != tenant || target.TenantId != tenant || source.Id == target.Id || source.CurrencyCode != target.CurrencyCode)
            throw new ArgumentException("Aynı işletmede, aynı para biriminde iki farklı hesap seçin.");
        if (amount is <= 0 or > 1000000000 || decimal.Round(amount, 2) != amount)
            throw new ArgumentException("Transfer tutarı pozitif, en fazla 1.000.000.000 TL ve iki ondalıklı olmalıdır.");
        if (date < source.OpeningDate || date < target.OpeningDate || date > new DateOnly(2100, 12, 31) || sequence <= 0)
            throw new ArgumentException("Transfer tarihi iki hesabın açılışından önce olamaz.");
        if (commissionAmount < 0 || commissionAmount >= amount || decimal.Round(commissionAmount, 2) != commissionAmount)
            throw new ArgumentException("Komisyon sıfır veya pozitif, iki ondalıklı ve transfer tutarından küçük olmalıdır.");
        if (commissionAmount > 0 && (source.Kind != FinancialAccountKind.Pos || target.Kind != FinancialAccountKind.Bank))
            throw new ArgumentException("Komisyon yalnızca POS hesabından banka hesabına aktarımda girilebilir.");
        CommissionAmount = commissionAmount;
        SourceAccountId = source.Id; SourceCode = source.Code; SourceName = source.Name;
        TargetAccountId = target.Id; TargetCode = target.Code; TargetName = target.Name; CurrencyCode = source.CurrencyCode;
        Amount = amount; OperationDate = date; Year = date.Year; Sequence = sequence; Number = $"HF-{Year}-{sequence:D6}";
        Description = string.IsNullOrWhiteSpace(description) ? "Hesaplar arası transfer" : RequireText(description, 500); RequestHash = RequireText(hash, 64);
    }
}
public sealed class TransferOutboxEvent : PostedEntity
{
    public Guid TransferId { get; private set; }
    public string EventType { get; private set; } = "AccountTransferPosted.v1";
    private TransferOutboxEvent() { }
    public TransferOutboxEvent(AccountTransfer transfer) { Id = Guid.NewGuid(); TenantId = transfer.TenantId; TransferId = transfer.Id; }
}

public sealed class PosCommissionExpense : PostedEntity
{
    public Guid TransferId { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly OperationDate { get; private set; }
    private PosCommissionExpense() { }
    public PosCommissionExpense(AccountTransfer transfer)
    {
        if (transfer.CommissionAmount <= 0) throw new ArgumentException("Komisyon gideri için pozitif komisyon gereklidir.");
        Id = transfer.Id; TenantId = transfer.TenantId; TransferId = transfer.Id; Amount = transfer.CommissionAmount; OperationDate = transfer.OperationDate;
    }
}
