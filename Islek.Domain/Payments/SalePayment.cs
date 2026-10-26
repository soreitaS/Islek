using Islek.Domain.Finance;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;

namespace Islek.Domain.Payments;

public enum PaymentMethod { Cash, Card, Bank }

public sealed class SalePayment : PostedEntity
{
    public Guid? CollectionId { get; private set; }
    public Guid SaleId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string SaleNumber { get; private set; } = null!;
    public string CustomerName { get; private set; } = null!;
    public Guid? AccountId { get; private set; }
    public string? AccountCode { get; private set; }
    public string? AccountName { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public string RequestHash { get; private set; } = null!;
    private SalePayment() { }
    public SalePayment(Guid id, Guid tenantId, Guid userId, Sale sale, decimal amount, PaymentMethod method,
        DateOnly date, int sequence, string hash, string? reference, FinancialAccount? account = null, Guid? collectionId = null)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); CreatedByUserId = RequireId(userId);
        if (sale.TenantId != tenantId) throw new ArgumentException("Satış bu işletmeye ait olmalıdır.");
        if (amount <= 0 || amount > sale.TotalAmount || decimal.Round(amount, 2) != amount)
            throw new ArgumentException("Tahsilat pozitif, en fazla iki ondalık olmalı ve satış toplamını aşmamalıdır.");
        if (!Enum.IsDefined(method)) throw new ArgumentException("Tahsilat yöntemi geçersiz.");
        if (date < sale.OperationDate || date > new DateOnly(2100, 12, 31) || sequence <= 0)
            throw new ArgumentException("Tahsilat tarihi satış tarihinden önce olamaz.");
        CollectionId = collectionId;
        SaleId = sale.Id; CustomerId = sale.CustomerId; SaleNumber = sale.Number; CustomerName = sale.CustomerName;
        Amount = amount; Method = method; OperationDate = date; Year = date.Year; Sequence = sequence;
        Number = $"TH-{Year}-{sequence:D6}"; RequestHash = RequireText(hash, 64);
        if (account is not null)
        {
            if (account.TenantId != tenantId || date < account.OpeningDate) throw new ArgumentException("Hesap bu işletmede olmalı ve işlem tarihi hesap açılışından önce olmamalıdır.");
            AccountId = account.Id; AccountCode = account.Code; AccountName = account.Name;
        }
        Reference = string.IsNullOrWhiteSpace(reference) ? null : RequireText(reference, 200);
    }
}

public sealed class PaymentOutboxEvent : PostedEntity
{
    public Guid PaymentId { get; private set; }
    public string EventType { get; private set; } = "SalePaymentReceived.v1";
    private PaymentOutboxEvent() { }
    public PaymentOutboxEvent(SalePayment payment) { Id = Guid.NewGuid(); TenantId = payment.TenantId; PaymentId = payment.Id; }
}
