using Islek.Domain.Common;
using Islek.Domain.Sales;

namespace Islek.Domain.Catalog;

public enum ProductKind { Stock, Service }
public enum StockStatus { Healthy, Low, OutOfStock }

public sealed class Product : TenantEntity
{
    public string Sku { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? Category { get; private set; }
    public string? Brand { get; private set; }
    public string? Barcode { get; private set; }
    public string Unit { get; private set; } = null!;
    public ProductKind Kind { get; private set; }
    public decimal UnitPrice { get; private set; }
    public decimal TaxRate { get; private set; }
    public PriceMode PriceMode { get; private set; }
    public string CurrencyCode { get; private set; } = "TRY";
    public bool IsActive { get; private set; } = true;
    public decimal? MinimumStockQuantity { get; private set; }
    private Product() { }

    public Product(Guid id, Guid tenantId, string sku, string name, string? barcode = null,
        string unit = "Adet", ProductKind kind = ProductKind.Stock)
    {
        if (!Enum.IsDefined(kind))
            throw new ArgumentOutOfRangeException(nameof(kind));
        Id = RequireId(id);
        TenantId = RequireId(tenantId);
        Sku = RequireText(sku, 64).ToUpperInvariant();
        Rename(name);
        SetBarcode(barcode);
        Unit = RequireText(unit, 20);
        Kind = kind;
    }

    public void SetClassification(string? category, string? brand)
    {
        Category = string.IsNullOrWhiteSpace(category) ? null : RequireText(category, 100);
        Brand = string.IsNullOrWhiteSpace(brand) ? null : RequireText(brand, 100);
    }
    public void SetActive(bool active) => IsActive = active;
    public void Rename(string name) => Name = RequireText(name, 200);
    public void SetBarcode(string? barcode) => Barcode = string.IsNullOrWhiteSpace(barcode) ? null : RequireText(barcode, 128);

    public void SetMinimumStockQuantity(decimal? quantity)
    {
        if (quantity is < 0 or > 1000000 || (quantity.HasValue && decimal.Round(quantity.Value, 4) != quantity.Value))
            throw new ArgumentException("Minimum stok 0–1.000.000 arasında ve en fazla dört ondalıklı olmalıdır.");
        if (Kind == ProductKind.Service && quantity.HasValue)
            throw new ArgumentException("Hizmet kartına minimum stok seviyesi tanımlanamaz.");
        MinimumStockQuantity = quantity;
    }

    public void SetSellingPrice(decimal unitPrice, decimal taxRate, PriceMode priceMode)
    {
        if (unitPrice is < 0 or > 1000000000 || decimal.Round(unitPrice, 4) != unitPrice)
            throw new ArgumentOutOfRangeException(nameof(unitPrice));
        if (taxRate is < 0 or > 100 || decimal.Round(taxRate, 2) != taxRate)
            throw new ArgumentOutOfRangeException(nameof(taxRate));
        if (!Enum.IsDefined(priceMode))
            throw new ArgumentOutOfRangeException(nameof(priceMode));
        UnitPrice = unitPrice;
        TaxRate = taxRate;
        PriceMode = priceMode;
    }
}
