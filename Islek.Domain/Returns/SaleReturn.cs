using Islek.Domain.Catalog;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;

namespace Islek.Domain.Returns;

public sealed record ReturnLineInput(Guid SaleLineId, decimal Quantity);
public sealed record ReturnedLineAmounts(decimal Quantity, decimal NetAmount, decimal TaxAmount, decimal NetCost, decimal DiscountAmount = 0, decimal DiscountNetAmount = 0);

public sealed class SaleReturn : PostedEntity
{
    public Guid SaleId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string SaleNumber { get; private set; } = null!;
    public string CustomerName { get; private set; } = null!;
    public Guid CreatedByUserId { get; private set; }
    public DateOnly OperationDate { get; private set; }
    public int Year { get; private set; }
    public int Sequence { get; private set; }
    public string Number { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public decimal NetAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public List<SaleReturnLine> Lines { get; private set; } = [];
    private SaleReturn() { }
    public SaleReturn(Guid id, Guid tenantId, Guid userId, Sale sale, DateOnly date, int sequence, string reason, string hash)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); CreatedByUserId = RequireId(userId);
        if (sale.TenantId != tenantId || date < sale.OperationDate || date > new DateOnly(2100, 12, 31) || sequence <= 0)
            throw new ArgumentException("İade tarihi satıştan önce olamaz; satış aynı işletmede olmalıdır.");
        SaleId = sale.Id; CustomerId = sale.CustomerId; SaleNumber = sale.Number; CustomerName = sale.CustomerName;
        OperationDate = date; Year = date.Year; Sequence = sequence; Number = $"IA-{Year}-{sequence:D6}";
        Reason = RequireText(reason, 500); RequestHash = RequireText(hash, 64);
    }
    public SaleReturnLine AddLine(SaleLine original, decimal quantity, ReturnedLineAmounts previous)
    {
        if (Lines.Count >= 100 || Lines.Any(x => x.SaleLineId == original.Id)) throw new ArgumentException("Bir satış satırı iadede bir kez seçilebilir.");
        var line = new SaleReturnLine(this, original, quantity, previous);
        Lines.Add(line); NetAmount += line.NetAmount; TaxAmount += line.TaxAmount; TotalAmount += line.TotalAmount;
        return line;
    }
}

public sealed class SaleReturnLine : PostedEntity
{
    public Guid ReturnId { get; private set; }
    public Guid SaleId { get; private set; }
    public Guid SaleLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Unit { get; private set; } = null!;
    public ProductKind Kind { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRate { get; private set; }
    public PriceMode PriceMode { get; private set; }
    public decimal UnitCost { get; private set; }
    public decimal NetCost { get; private set; }
    public DiscountKind DiscountKind { get; private set; }
    public decimal DiscountValue { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal DiscountNetAmount { get; private set; }
    public string? DiscountReason { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    private SaleReturnLine() { }
    internal SaleReturnLine(SaleReturn document, SaleLine original, decimal quantity, ReturnedLineAmounts previous)
    {
        if (original.TenantId != document.TenantId || original.SaleId != document.SaleId || quantity <= 0 ||
            decimal.Round(quantity, 4) != quantity || previous.Quantity < 0 || previous.Quantity + quantity > original.Quantity)
            throw new ArgumentException("İade miktarı pozitif ve kalan iade edilebilir miktar kadar olmalıdır.");
        Id = Guid.NewGuid(); TenantId = document.TenantId; ReturnId = document.Id; SaleId = document.SaleId;
        SaleLineId = original.Id; ProductId = original.ProductId; Sku = original.Sku; Name = original.Name; Unit = original.Unit; Kind = original.Kind;
        Quantity = quantity; UnitPrice = original.UnitPrice; TaxRate = original.TaxRate; PriceMode = original.PriceMode; UnitCost = original.UnitCost;
        // Allocate cumulatively from immutable original totals. The final return reverses every remaining cent.
        decimal Allocate(decimal total, decimal already) =>
            (previous.Quantity + quantity == original.Quantity ? total : decimal.Round(total * ((previous.Quantity + quantity) / original.Quantity), 2, MidpointRounding.AwayFromZero)) - already;
        DiscountKind = original.DiscountKind; DiscountValue = original.DiscountValue; DiscountReason = original.DiscountReason;
        DiscountAmount = Allocate(original.DiscountAmount, previous.DiscountAmount);
        DiscountNetAmount = Allocate(original.DiscountNetAmount, previous.DiscountNetAmount);
        NetAmount = Allocate(original.NetAmount, previous.NetAmount); TaxAmount = Allocate(original.TaxAmount, previous.TaxAmount);
        NetCost = Allocate(original.NetCost, previous.NetCost); TotalAmount = NetAmount + TaxAmount;
    }
}
public sealed class ReturnOutboxEvent : PostedEntity
{
    public Guid ReturnId { get; private set; }
    public string EventType { get; private set; } = "SaleReturned.v1";
    private ReturnOutboxEvent() { }
    public ReturnOutboxEvent(SaleReturn document) { Id = Guid.NewGuid(); TenantId = document.TenantId; ReturnId = document.Id; }
}
