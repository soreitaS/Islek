using Islek.Domain.Finance;
using Islek.Domain.Payments;

namespace Islek.Domain.Purchasing;

public sealed class SupplierRefund : PostedEntity
{
    public Guid ReceiptId { get; private set; }
    public Guid SupplierId { get; private set; }
    public string ReceiptNumber { get; private set; } = null!;
    public string SupplierName { get; private set; } = null!;
    public Guid AccountId { get; private set; }
    public string AccountCode { get; private set; } = null!;
    public string AccountName { get; private set; } = null!;
    public string CreatedByName { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public string RequestHash { get; private set; } = null!;
    private SupplierRefund() { }
    public SupplierRefund(Guid id, Guid tenantId, Guid userId, GoodsReceipt receipt, decimal amount, PaymentMethod method,
        DateOnly date, int sequence, string hash, string? reference, FinancialAccount account, string userName)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); CreatedByUserId = RequireId(userId);
        if (receipt.TenantId != tenantId) throw new ArgumentException("Mal girişi bu işletmeye ait olmalıdır.");
        if (amount <= 0 || amount > receipt.TotalAmount || decimal.Round(amount, 2) != amount)
            throw new ArgumentException("Tedarikçiden para iadesi pozitif, en fazla iki ondalık olmalı ve mal girişi toplamını aşmamalıdır.");
        if (method is not (PaymentMethod.Cash or PaymentMethod.Bank)) throw new ArgumentException("Tedarikçiden para iadesi yöntemi geçersiz.");
        if (date < receipt.OperationDate || date > new DateOnly(2100, 12, 31) || sequence <= 0)
            throw new ArgumentException("Tedarikçiden para iadesi tarihi mal girişi tarihinden önce olamaz.");
        ReceiptId = receipt.Id; SupplierId = receipt.SupplierId; ReceiptNumber = receipt.Number; SupplierName = receipt.SupplierName;
        Amount = amount; Method = method; OperationDate = date; Year = date.Year; Sequence = sequence;
        Number = $"TI-{Year}-{sequence:D6}"; RequestHash = RequireText(hash, 64);
        CreatedByName = RequireText(userName, 200);
        if (account.Kind != (method == PaymentMethod.Cash ? FinancialAccountKind.Cash : FinancialAccountKind.Bank))
            throw new ArgumentException("Nakit için kasa, banka için banka hesabı seçin.");
        if (account.TenantId != tenantId || date < account.OpeningDate) throw new ArgumentException("Hesap bu işletmede olmalı ve işlem tarihi hesap açılışından önce olmamalıdır.");
        AccountId = account.Id; AccountCode = account.Code; AccountName = account.Name;
        Reference = string.IsNullOrWhiteSpace(reference) ? null : RequireText(reference, 200);
    }
}

public sealed class SupplierRefundOutboxEvent : PostedEntity
{
    public Guid SupplierRefundId { get; private set; }
    public string EventType { get; private set; } = "SupplierRefundRecorded.v1";
    private SupplierRefundOutboxEvent() { }
    public SupplierRefundOutboxEvent(SupplierRefund payment) { Id = Guid.NewGuid(); TenantId = payment.TenantId; SupplierRefundId = payment.Id; }
}
