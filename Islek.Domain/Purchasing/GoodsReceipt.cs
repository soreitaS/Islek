using Islek.Domain.Catalog;
using Islek.Domain.Inventory;
using Islek.Domain.Returns;
using Islek.Domain.Refunds;
using Islek.Domain.Payments;
using Islek.Domain.Common;
using Islek.Domain.Parties;
using Islek.Domain.Sales;

namespace Islek.Domain.Purchasing;

// Posted documents and their movements are append-only. Corrections require reversal documents.
public abstract class PostedEntity : TenantEntity;

public sealed record ReceiptLineInput(Guid ProductId, decimal Quantity, decimal UnitPrice, decimal TaxRate, PriceMode PriceMode);

public sealed class GoodsReceipt : PostedEntity
{
    public Guid SupplierId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string SupplierCode { get; private set; } = null!;
    public string SupplierName { get; private set; } = null!;
    public DateOnly OperationDate { get; private set; }
    public int Sequence { get; private set; }
    public int Year { get; private set; }
    public string Number { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public string? Reference { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public List<GoodsReceiptLine> Lines { get; private set; } = [];

    private GoodsReceipt() { }
    public GoodsReceipt(Guid id, Guid tenantId, Guid userId, Party supplier, DateOnly date, int sequence,
        string requestHash, string? reference, IReadOnlyList<(Product Product, ReceiptLineInput Input)> lines)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); CreatedByUserId = RequireId(userId);
        if (supplier.TenantId != tenantId || !supplier.IsActive || !supplier.IsSupplier)
            throw new ArgumentException("Aktif bir tedarikçi seçin.");
        if (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31) || sequence <= 0 || lines.Count is < 1 or > 100)
            throw new ArgumentException("Tarih veya satır sayısı geçersiz.");
        SupplierId = supplier.Id; SupplierCode = supplier.Code; SupplierName = supplier.Name;
        OperationDate = date; Year = date.Year; Sequence = sequence; Number = $"MG-{Year}-{sequence:D6}";
        RequestHash = RequireText(requestHash, 64);
        Reference = string.IsNullOrWhiteSpace(reference) ? null : RequireText(reference, 200);
        foreach (var (product, input) in lines)
            Lines.Add(new GoodsReceiptLine(this, Lines.Count + 1, product, input));
        NetAmount = Lines.Sum(x => x.NetAmount); TaxAmount = Lines.Sum(x => x.TaxAmount); TotalAmount = Lines.Sum(x => x.TotalAmount);
    }
}

public sealed class GoodsReceiptLine : PostedEntity
{
    public Guid ReceiptId { get; private set; }
    public int Position { get; private set; }
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Unit { get; private set; } = null!;
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRate { get; private set; }
    public PriceMode PriceMode { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    private GoodsReceiptLine() { }
    internal GoodsReceiptLine(GoodsReceipt receipt, int position, Product product, ReceiptLineInput input)
    {
        if (product.TenantId != receipt.TenantId || !product.IsActive || product.Kind != ProductKind.Stock || product.Id != input.ProductId)
            throw new ArgumentException("Mal girişinde aktif bir stok ürünü seçin.");
        if (input.Quantity is <= 0 or > 1000000 || input.UnitPrice is < 0 or > 1000000000 ||
            decimal.Round(input.Quantity, 4) != input.Quantity || decimal.Round(input.UnitPrice, 4) != input.UnitPrice ||
            decimal.Round(input.TaxRate, 2) != input.TaxRate)
            throw new ArgumentException("Miktar/fiyat en fazla dört, KDV en fazla iki ondalık içermelidir.");
        var amounts = SaleCalculator.CalculateLine(input.Quantity, input.UnitPrice, input.TaxRate, input.PriceMode);
        Id = Guid.NewGuid(); TenantId = receipt.TenantId; ReceiptId = receipt.Id; Position = position;
        ProductId = product.Id; Sku = product.Sku; Name = product.Name; Unit = product.Unit;
        Quantity = input.Quantity; UnitPrice = input.UnitPrice; TaxRate = input.TaxRate; PriceMode = input.PriceMode;
        NetAmount = amounts.NetAmount; TaxAmount = amounts.TaxAmount; TotalAmount = amounts.TotalAmount;
    }
}

public sealed class StockMovement : PostedEntity
{
    public Guid? PurchaseReturnLineId { get; private set; }
    public Guid? CountId { get; private set; }
    public Guid? ReturnLineId { get; private set; }
    public Guid? ReceiptLineId { get; private set; }
    public Guid? SaleLineId { get; private set; }
    public Guid ProductId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal NetCost { get; private set; }
    private StockMovement() { }
    public StockMovement(PurchaseReturnLine line)
    {
        Id = Guid.NewGuid(); TenantId = line.TenantId; PurchaseReturnLineId = line.Id; ProductId = line.ProductId;
        Quantity = -line.Quantity; NetCost = -line.NetCost;
    }
    public StockMovement(GoodsReceiptLine line)
    {
        Id = Guid.NewGuid(); TenantId = line.TenantId; ReceiptLineId = line.Id; ProductId = line.ProductId;
        Quantity = line.Quantity; NetCost = line.NetAmount;
    }
    public StockMovement(SaleLine line)
    {
        if (line.Kind != ProductKind.Stock) throw new ArgumentException("Hizmet için stok hareketi oluşturulamaz.");
        Id = Guid.NewGuid(); TenantId = line.TenantId; SaleLineId = line.Id; ProductId = line.ProductId;
        Quantity = -line.Quantity; NetCost = -line.NetCost;
    }
    public StockMovement(StockCount count)
    {
        Id = Guid.NewGuid(); TenantId = count.TenantId; CountId = count.Id; ProductId = count.ProductId;
        Quantity = count.Difference; NetCost = count.NetCost;
    }
    public StockMovement(SaleReturnLine line)
    {
        if (line.Kind != ProductKind.Stock) throw new ArgumentException("Hizmet için stok hareketi oluşturulamaz.");
        Id = Guid.NewGuid(); TenantId = line.TenantId; ReturnLineId = line.Id; ProductId = line.ProductId;
        Quantity = line.Quantity; NetCost = line.NetCost;
    }
}

public sealed class PartyMovement : PostedEntity
{
    public Guid? CollectionId { get; private set; }
    public PartyMovement(Islek.Domain.Payments.CustomerCollection collection)
    {
        Id = Guid.NewGuid(); TenantId = collection.TenantId; CollectionId = collection.Id; PartyId = collection.CustomerId; Amount = -collection.Amount;
    }
    public Guid? OpeningBalanceId { get; private set; }
    public PartyMovement(Islek.Domain.Parties.PartyOpeningBalance opening)
    {
        Id = Guid.NewGuid(); TenantId = opening.TenantId; OpeningBalanceId = opening.Id; PartyId = opening.PartyId; Amount = opening.MovementAmount;
    }
    public Guid? PurchaseReturnId { get; private set; }
    public Guid? SupplierRefundId { get; private set; }
    public Guid? SupplierPaymentId { get; private set; }
    public Guid? RefundId { get; private set; }
    public Guid? ReturnId { get; private set; }
    public Guid? PaymentId { get; private set; }
    public Guid? ReceiptId { get; private set; }
    public Guid? SaleId { get; private set; }
    public Guid PartyId { get; private set; }
    // Positive: receivable from party. Negative: payable to party. TRY, tax included.
    public decimal Amount { get; private set; }
    private PartyMovement() { }
    public PartyMovement(PurchaseReturn document)
    {
        Id = Guid.NewGuid(); TenantId = document.TenantId; PurchaseReturnId = document.Id; PartyId = document.SupplierId; Amount = document.TotalAmount;
    }
    public PartyMovement(GoodsReceipt receipt)
    {
        Id = Guid.NewGuid(); TenantId = receipt.TenantId; ReceiptId = receipt.Id;
        PartyId = receipt.SupplierId; Amount = -receipt.TotalAmount;
    }
    public PartyMovement(Sale sale)
    {
        Id = Guid.NewGuid(); TenantId = sale.TenantId; SaleId = sale.Id; PartyId = sale.CustomerId; Amount = sale.TotalAmount;
    }
    public PartyMovement(SalePayment payment)
    {
        Id = Guid.NewGuid(); TenantId = payment.TenantId; PaymentId = payment.Id; PartyId = payment.CustomerId; Amount = -payment.Amount;
    }
    public PartyMovement(SupplierRefund refund)
    {
        Id = Guid.NewGuid(); TenantId = refund.TenantId; SupplierRefundId = refund.Id; PartyId = refund.SupplierId; Amount = -refund.Amount;
    }
    public PartyMovement(SupplierPayment payment)
    {
        Id = Guid.NewGuid(); TenantId = payment.TenantId; SupplierPaymentId = payment.Id; PartyId = payment.SupplierId; Amount = payment.Amount;
    }
    public PartyMovement(SaleRefund refund)
    {
        Id = Guid.NewGuid(); TenantId = refund.TenantId; RefundId = refund.Id; PartyId = refund.CustomerId; Amount = refund.Amount;
    }
    public PartyMovement(SaleReturn document)
    {
        Id = Guid.NewGuid(); TenantId = document.TenantId; ReturnId = document.Id; PartyId = document.CustomerId; Amount = -document.TotalAmount;
    }
}

public sealed class ReceiptOutboxEvent : PostedEntity
{
    public Guid ReceiptId { get; private set; }
    public string EventType { get; private set; } = "GoodsReceived.v1";
    private ReceiptOutboxEvent() { }
    public ReceiptOutboxEvent(GoodsReceipt receipt) { Id = Guid.NewGuid(); TenantId = receipt.TenantId; ReceiptId = receipt.Id; }
}
