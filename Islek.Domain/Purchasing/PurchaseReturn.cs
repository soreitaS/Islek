using Islek.Domain.Sales;

namespace Islek.Domain.Purchasing;

public sealed record PurchaseReturnLineInput(Guid ReceiptLineId, decimal Quantity);
public sealed record PurchasedReturnAmounts(decimal Quantity, decimal NetAmount, decimal TaxAmount, decimal NetCost);

public sealed class PurchaseReturn : PostedEntity
{
    public Guid ReceiptId { get; private set; }
    public Guid SupplierId { get; private set; }
    public string ReceiptNumber { get; private set; } = null!;
    public string SupplierName { get; private set; } = null!;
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
    public decimal NetCost { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public List<PurchaseReturnLine> Lines { get; private set; } = [];
    private PurchaseReturn() { }
    public PurchaseReturn(Guid id, Guid tenantId, Guid userId, GoodsReceipt receipt, DateOnly date, int sequence, string reason, string hash, string userName)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); CreatedByUserId = RequireId(userId);
        if (receipt.TenantId != tenantId || date < receipt.OperationDate || date > new DateOnly(2100, 12, 31) || sequence <= 0)
            throw new ArgumentException("İade tarihi mal girişinden önce olamaz; mal girişi aynı işletmede olmalıdır.");
        ReceiptId = receipt.Id; SupplierId = receipt.SupplierId; ReceiptNumber = receipt.Number; SupplierName = receipt.SupplierName;
        OperationDate = date; Year = date.Year; Sequence = sequence; Number = $"AI-{Year}-{sequence:D6}";
        CreatedByName = RequireText(userName, 200); Reason = RequireText(reason, 500); RequestHash = RequireText(hash, 64);
    }
    public PurchaseReturnLine AddLine(GoodsReceiptLine original, decimal quantity, PurchasedReturnAmounts previous, decimal netCost)
    {
        if (Lines.Count >= 100 || Lines.Any(x => x.ReceiptLineId == original.Id)) throw new ArgumentException("Bir mal girişi satırı iadede bir kez seçilebilir.");
        var line = new PurchaseReturnLine(this, original, quantity, previous, netCost);
        Lines.Add(line); NetAmount += line.NetAmount; TaxAmount += line.TaxAmount; TotalAmount += line.TotalAmount; NetCost += line.NetCost;
        return line;
    }
}

public sealed class PurchaseReturnLine : PostedEntity
{
    public Guid ReturnId { get; private set; }
    public Guid ReceiptId { get; private set; }
    public Guid ReceiptLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Unit { get; private set; } = null!;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRate { get; private set; }
    public PriceMode PriceMode { get; private set; }
    public decimal NetCost { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    private PurchaseReturnLine() { }
    internal PurchaseReturnLine(PurchaseReturn document, GoodsReceiptLine original, decimal quantity, PurchasedReturnAmounts previous, decimal netCost)
    {
        if (original.TenantId != document.TenantId || original.ReceiptId != document.ReceiptId || quantity <= 0 ||
            decimal.Round(quantity, 4) != quantity || previous.Quantity < 0 || previous.Quantity + quantity > original.Quantity || netCost < 0 || decimal.Round(netCost, 2) != netCost)
            throw new ArgumentException("İade miktarı pozitif ve kalan iade edilebilir miktar kadar olmalıdır.");
        Id = Guid.NewGuid(); TenantId = document.TenantId; ReturnId = document.Id; ReceiptId = document.ReceiptId;
        ReceiptLineId = original.Id; ProductId = original.ProductId; Sku = original.Sku; Name = original.Name; Unit = original.Unit;
        Quantity = quantity; UnitPrice = original.UnitPrice; TaxRate = original.TaxRate; PriceMode = original.PriceMode;
        // Allocate cumulatively from immutable original totals. The final return reverses every remaining cent.
        decimal Allocate(decimal total, decimal already) =>
            (previous.Quantity + quantity == original.Quantity ? total : decimal.Round(total * ((previous.Quantity + quantity) / original.Quantity), 2, MidpointRounding.AwayFromZero)) - already;
        NetAmount = Allocate(original.NetAmount, previous.NetAmount); TaxAmount = Allocate(original.TaxAmount, previous.TaxAmount);
        NetCost = netCost; TotalAmount = NetAmount + TaxAmount;
    }
}
public sealed class PurchaseReturnOutboxEvent : PostedEntity
{
    public Guid ReturnId { get; private set; }
    public string EventType { get; private set; } = "PurchaseReturned.v1";
    private PurchaseReturnOutboxEvent() { }
    public PurchaseReturnOutboxEvent(PurchaseReturn document) { Id = Guid.NewGuid(); TenantId = document.TenantId; ReturnId = document.Id; }
}
