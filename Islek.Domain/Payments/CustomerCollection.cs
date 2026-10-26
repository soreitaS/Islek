using Islek.Domain.Finance;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;
namespace Islek.Domain.Payments;

public sealed class CustomerCollection : PostedEntity
{
    public Guid CustomerId { get; private set; }
    public string CustomerName { get; private set; } = null!;
    public Guid AccountId { get; private set; }
    public string AccountCode { get; private set; } = null!;
    public decimal Amount { get; private set; }
    public PaymentMethod Method { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public string? Reference { get; private set; }
    public string RequestHash { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    private CustomerCollection() { }
    public CustomerCollection(Guid id, Party party, FinancialAccount account, decimal amount, PaymentMethod method, DateOnly date,
        int sequence, string? reference, string hash, Guid actor, string name)
    {
        if (!party.IsCustomer || party.IsGeneralCustomer || !party.IsActive || account.TenantId != party.TenantId) throw new ArgumentException("Geçerli müşteri ve hesap gereklidir.");
        if (amount is <= 0 or > 1000000000 || decimal.Round(amount,2) != amount || !Enum.IsDefined(method)) throw new ArgumentException("Pozitif iki ondalıklı tutar ve yöntem gereklidir.");
        if (date < account.OpeningDate || date < new DateOnly(2000,1,1) || date > new DateOnly(2100,12,31) || sequence < 1) throw new ArgumentException("Tahsilat tarihi geçersiz.");
        Id = RequireId(id); TenantId = party.TenantId; CustomerId = party.Id; CustomerName = party.Name;
        AccountId = account.Id; AccountCode = account.Code; Amount = amount; Method = method; OperationDate = date;
        Year = date.Year; Sequence = sequence; Number = $"TT-{Year}-{sequence:D6}";
        Reference = string.IsNullOrWhiteSpace(reference) ? null : RequireText(reference,200); RequestHash = RequireText(hash,64);
        CreatedByUserId = RequireId(actor); CreatedByName = RequireText(name,200);
    }
}
public enum CollectionTarget { Sale, Opening }
public sealed class CollectionAllocation : PostedEntity
{
    public Guid CollectionId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid? SaleId { get; private set; }
    public Guid? OpeningBalanceId { get; private set; }
    public Guid? SalePaymentId { get; private set; }
    public string DocumentNumber { get; private set; } = null!;
    public decimal Amount { get; private set; }
    private CollectionAllocation() { }
    public CollectionAllocation(Guid id, CustomerCollection collection, CollectionTarget target, Guid targetId, string number, decimal amount)
    {
        if (amount <= 0 || decimal.Round(amount,2) != amount || !Enum.IsDefined(target)) throw new ArgumentException("Geçerli dağıtım gereklidir.");
        Id = RequireId(id); TenantId = collection.TenantId; CollectionId = collection.Id; CustomerId = collection.CustomerId;
        SaleId = target == CollectionTarget.Sale ? RequireId(targetId) : null;
        OpeningBalanceId = target == CollectionTarget.Opening ? RequireId(targetId) : null;
        SalePaymentId = SaleId.HasValue ? Id : null; DocumentNumber = RequireText(number,40); Amount = amount;
    }
}
public sealed class CollectionOutboxEvent : PostedEntity
{
    public Guid CollectionId { get; private set; }
    public string EventType { get; private set; } = "CustomerCollectionReceived.v1";
    private CollectionOutboxEvent() { }
    public CollectionOutboxEvent(CustomerCollection collection) { Id = Guid.NewGuid(); TenantId = collection.TenantId; CollectionId = collection.Id; }
}
