using Islek.Domain.Payments;
using Islek.Domain.Refunds;
using Islek.Domain.Purchasing;

namespace Islek.Domain.Finance;

public enum FinancialAccountKind { Cash, Bank, Pos }

public sealed class FinancialAccount : PostedEntity
{
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public FinancialAccountKind Kind { get; private set; }
    public string CurrencyCode { get; private set; } = "TRY";
    public DateOnly OpeningDate { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    private FinancialAccount() { }
    public FinancialAccount(Guid id, Guid tenantId, string code, string name, FinancialAccountKind kind,
        DateOnly date, Guid userId, string userName, string hash)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); Code = RequireText(code, 64).ToUpperInvariant(); Name = RequireText(name, 200);
        if (!Enum.IsDefined(kind) || date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31))
            throw new ArgumentException("Hesap türü veya açılış tarihi geçersiz.");
        Kind = kind; OpeningDate = date; CreatedByUserId = RequireId(userId); CreatedByName = RequireText(userName, 200); RequestHash = RequireText(hash, 64);
    }
}

public sealed class AccountMovement : PostedEntity
{
    public Guid? CollectionId { get; private set; }
    public AccountMovement(CustomerCollection collection)
    {
        Initialize(collection.TenantId, collection.AccountId, collection.OperationDate, collection.Amount, $"{collection.Number} · Toplu tahsilat");
        CollectionId = collection.Id; Source = "CustomerCollection";
    }
    public Guid AccountId { get; private set; }
    public Guid? ExpenseId { get; private set; }
    public Guid? TransferOutId { get; private set; }
    public Guid? TransferInId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public Guid? RefundId { get; private set; }
    public Guid? SupplierRefundId { get; private set; }
    public Guid? SupplierPaymentId { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public string Source { get; private set; } = "Opening";
    public decimal Amount { get; private set; }
    public string Description { get; private set; } = null!;
    private AccountMovement() { }
    public AccountMovement(FinancialAccount account, decimal amount, string? description)
    {
        if (amount is < -1000000000 or > 1000000000 || decimal.Round(amount, 2) != amount || (account.Kind == FinancialAccountKind.Cash && amount < 0))
            throw new ArgumentException("Açılış bakiyesi en fazla iki ondalıklı ve ±1.000.000.000 TL arasında olmalıdır. Nakit kasa eksi açılamaz.");
        Id = Guid.NewGuid(); TenantId = account.TenantId; AccountId = account.Id; OperationDate = account.OpeningDate;
        Amount = amount; Description = string.IsNullOrWhiteSpace(description) ? "Açılış bakiyesi" : RequireText(description, 500);
    }
    public AccountMovement(SalePayment payment)
    {
        Initialize(payment.TenantId, payment.AccountId, payment.OperationDate, payment.Amount, $"{payment.Number} · Tahsilat");
        Source = "SalePayment"; PaymentId = payment.Id;
    }
    public AccountMovement(SaleRefund refund)
    {
        Initialize(refund.TenantId, refund.AccountId, refund.OperationDate, -refund.Amount, $"{refund.Number} · Müşteriye para iadesi");
        Source = "SaleRefund"; RefundId = refund.Id;
    }
    public AccountMovement(SupplierRefund refund)
    {
        Initialize(refund.TenantId, refund.AccountId, refund.OperationDate, refund.Amount, $"{refund.Number} · Tedarikçiden para iadesi");
        Source = "SupplierRefund"; SupplierRefundId = refund.Id;
    }
    public AccountMovement(SupplierPayment payment)
    {
        Initialize(payment.TenantId, payment.AccountId, payment.OperationDate, -payment.Amount, $"{payment.Number} · Tedarikçi ödemesi");
        Source = "SupplierPayment"; SupplierPaymentId = payment.Id;
    }
    public AccountMovement(AccountTransfer transfer, bool outgoing)
    {
        Initialize(transfer.TenantId, outgoing ? transfer.SourceAccountId : transfer.TargetAccountId, transfer.OperationDate,
            outgoing ? -transfer.Amount : transfer.NetAmount,
            $"{transfer.Number} · {(outgoing ? "Transfer çıkışı → " + transfer.TargetCode : "Transfer girişi ← " + transfer.SourceCode)}");
        Source = outgoing ? "TransferOut" : "TransferIn";
        TransferOutId = outgoing ? transfer.Id : null; TransferInId = outgoing ? null : transfer.Id;
    }
    public AccountMovement(BusinessExpense expense)
    {
        Initialize(expense.TenantId, expense.AccountId, expense.OperationDate, -expense.Amount, $"{expense.Number} · İşletme gideri");
        Source = "BusinessExpense"; ExpenseId = expense.Id;
    }
    private void Initialize(Guid tenant, Guid? accountId, DateOnly date, decimal amount, string description)
    {
        Id = Guid.NewGuid(); TenantId = tenant; AccountId = RequireId(accountId ?? Guid.Empty); OperationDate = date; Amount = amount; Description = description;
    }
}

public sealed class AccountOutboxEvent : PostedEntity
{
    public Guid AccountId { get; private set; }
    public string EventType { get; private set; } = "FinancialAccountOpened.v1";
    private AccountOutboxEvent() { }
    public AccountOutboxEvent(FinancialAccount account) { Id = Guid.NewGuid(); TenantId = account.TenantId; AccountId = account.Id; }
}
