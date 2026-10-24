using Islek.Domain.Purchasing;

namespace Islek.Domain.Finance;

public enum ExpenseCategory { Rent, Electricity, Water, Internet, Shipping, Personnel, Maintenance, Other }

public sealed class BusinessExpense : PostedEntity
{
    public Guid AccountId { get; private set; }
    public string AccountCode { get; private set; } = null!;
    public string AccountName { get; private set; } = null!;
    public string CurrencyCode { get; private set; } = "TRY";
    public ExpenseCategory Category { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public string Description { get; private set; } = null!;
    public string? Reference { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    private BusinessExpense() { }
    public BusinessExpense(Guid id, Guid tenant, Guid user, string userName, FinancialAccount account, ExpenseCategory category,
        decimal amount, DateOnly date, int sequence, string description, string? reference, string hash)
    {
        Id = RequireId(id); TenantId = RequireId(tenant); CreatedByUserId = RequireId(user); CreatedByName = RequireText(userName, 200);
        if (account.TenantId != tenant || account.Kind == FinancialAccountKind.Pos) throw new ArgumentException("Bu işletmede bir nakit kasa veya banka hesabı seçin.");
        if (!Enum.IsDefined(category)) throw new ArgumentException("Geçerli bir gider kategorisi seçin.");
        if (amount is <= 0 or > 1000000000 || decimal.Round(amount, 2) != amount) throw new ArgumentException("Gider tutarı pozitif, en fazla 1.000.000.000 TL ve iki ondalıklı olmalıdır.");
        if (date < account.OpeningDate || date > new DateOnly(2100, 12, 31) || sequence <= 0) throw new ArgumentException("Gider tarihi hesap açılışından önce olamaz.");
        AccountId = account.Id; AccountCode = account.Code; AccountName = account.Name; CurrencyCode = account.CurrencyCode;
        Category = category; Amount = amount; OperationDate = date; Year = date.Year; Sequence = sequence; Number = $"GD-{Year}-{sequence:D6}";
        Description = RequireText(description, 500); Reference = string.IsNullOrWhiteSpace(reference) ? null : RequireText(reference, 200); RequestHash = RequireText(hash, 64);
    }
}
public sealed class ExpenseOutboxEvent : PostedEntity
{
    public Guid ExpenseId { get; private set; }
    public string EventType { get; private set; } = "BusinessExpensePaid.v1";
    private ExpenseOutboxEvent() { }
    public ExpenseOutboxEvent(BusinessExpense expense) { Id = Guid.NewGuid(); TenantId = expense.TenantId; ExpenseId = expense.Id; }
}
