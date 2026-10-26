using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;

namespace Islek.Domain.Sales;

public sealed record SaleLineInput(Guid ProductId, decimal Quantity, decimal UnitPrice, decimal TaxRate, PriceMode PriceMode, DiscountKind DiscountKind = DiscountKind.None, decimal DiscountValue = 0, string? DiscountReason = null);

public sealed class Sale : PostedEntity
{
    public Guid CustomerId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CustomerCode { get; private set; } = null!;
    public string CustomerName { get; private set; } = null!;
    public DateOnly OperationDate { get; private set; }
    public bool PaidAtCheckout { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public int Sequence { get; private set; }
    public int Year { get; private set; }
    public string Number { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public string? Reference { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public List<SaleLine> Lines { get; private set; } = [];
    private Sale() { }
    public Sale(Guid id, Guid tenantId, Guid userId, Party customer, DateOnly date, int sequence, string hash, string? reference, DateOnly? dueDate = null, bool paidAtCheckout = false)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); CreatedByUserId = RequireId(userId);
        if (customer.TenantId != tenantId || !customer.IsActive || !customer.IsCustomer)
            throw new ArgumentException("Aktif bir müşteri seçin.");
        if (customer.IsGeneralCustomer && !paidAtCheckout) throw new ArgumentException("Genel Müşteri ile yalnız peşin satış yapılabilir.");
        if (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31) || sequence <= 0)
            throw new ArgumentException("İşlem tarihi geçersiz.");
        if (dueDate.HasValue && (dueDate < date || dueDate > new DateOnly(2100, 12, 31)))
            throw new ArgumentException("Vade tarihi satış tarihinden önce veya 2100 yılından sonra olamaz.");
        CustomerId = customer.Id; CustomerCode = customer.Code; CustomerName = customer.Name;
        OperationDate = date; Year = date.Year; Sequence = sequence; Number = $"ST-{Year}-{sequence:D6}";
        if (paidAtCheckout && dueDate.HasValue) throw new ArgumentException("Peşin satışa vade girilemez.");
        PaidAtCheckout = paidAtCheckout;
        DueDate = dueDate;
        RequestHash = RequireText(hash, 64); Reference = string.IsNullOrWhiteSpace(reference) ? null : RequireText(reference, 200);
    }
    public SaleLine AddLine(Product product, SaleLineInput input, decimal unitCost, decimal netCost)
    {
        if (Lines.Count >= 100) throw new ArgumentException("En fazla 100 satır kaydedilebilir.");
        var line = new SaleLine(this, Lines.Count + 1, product, input, unitCost, netCost);
        Lines.Add(line); NetAmount += line.NetAmount; TaxAmount += line.TaxAmount; TotalAmount += line.TotalAmount;
        return line;
    }
}

public sealed class SaleLine : PostedEntity
{
    public Guid SaleId { get; private set; }
    public int Position { get; private set; }
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string Unit { get; private set; } = null!;
    public ProductKind Kind { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRate { get; private set; }
    public PriceMode PriceMode { get; private set; }
    public DiscountKind DiscountKind { get; private set; }
    public decimal DiscountValue { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal DiscountNetAmount { get; private set; }
    public string? DiscountReason { get; private set; }
    public decimal NetAmount { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal UnitCost { get; private set; }
    public decimal NetCost { get; private set; }
    private SaleLine() { }
    internal SaleLine(Sale sale, int position, Product product, SaleLineInput input, decimal unitCost, decimal netCost)
    {
        if (product.TenantId != sale.TenantId || product.Id != input.ProductId || !product.IsActive)
            throw new ArgumentException("Bu işletmede aktif bir ürün seçin.");
        if (input.Quantity is <= 0 or > 1000000 || input.UnitPrice is < 0 or > 1000000000 ||
            decimal.Round(input.Quantity, 4) != input.Quantity || decimal.Round(input.UnitPrice, 4) != input.UnitPrice ||
            decimal.Round(input.TaxRate, 2) != input.TaxRate)
            throw new ArgumentException("Miktar/fiyat en fazla dört, KDV en fazla iki ondalık içermelidir.");
        if (unitCost < 0 || netCost < 0 || decimal.Round(unitCost, 8) != unitCost || decimal.Round(netCost, 2) != netCost ||
            (product.Kind == ProductKind.Service && (unitCost != 0 || netCost != 0)))
            throw new ArgumentException("Satış maliyeti geçersiz.");
        var amounts = SaleCalculator.CalculateLine(input.Quantity, input.UnitPrice, input.TaxRate, input.PriceMode, input.DiscountKind, input.DiscountValue);
        Id = Guid.NewGuid(); TenantId = sale.TenantId; SaleId = sale.Id; Position = position;
        ProductId = product.Id; Sku = product.Sku; Name = product.Name; Unit = product.Unit; Kind = product.Kind;
        Quantity = input.Quantity; UnitPrice = input.UnitPrice; TaxRate = input.TaxRate; PriceMode = input.PriceMode;
        if (input.DiscountKind == DiscountKind.None && !string.IsNullOrWhiteSpace(input.DiscountReason))
            throw new ArgumentException("İskonto nedeni yalnız indirimli satırda girilebilir.");
        DiscountKind = input.DiscountKind; DiscountValue = input.DiscountValue;
        DiscountAmount = amounts.DiscountAmount; DiscountNetAmount = amounts.DiscountNetAmount;
        DiscountReason = input.DiscountKind == DiscountKind.None ? null : RequireText(input.DiscountReason!, 500);
        NetAmount = amounts.NetAmount; TaxAmount = amounts.TaxAmount; TotalAmount = amounts.TotalAmount;
        UnitCost = unitCost; NetCost = netCost;
    }
}

public sealed class SaleOutboxEvent : PostedEntity
{
    public Guid SaleId { get; private set; }
    public string EventType { get; private set; } = "SalePosted.v1";
    private SaleOutboxEvent() { }
    public SaleOutboxEvent(Sale sale) { Id = Guid.NewGuid(); TenantId = sale.TenantId; SaleId = sale.Id; }
}
