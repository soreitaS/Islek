using System.ComponentModel.DataAnnotations;

namespace Islek.Web.Models;

public sealed record ProductInfo(Guid Id, string Sku, string Name, string? Barcode, string Unit, string Kind,
    decimal UnitPrice, decimal TaxRate, string PriceMode, string CurrencyCode, uint Version,
    decimal? StockQuantity, decimal? MinimumStockQuantity, string? Category, string? Brand, bool IsActive, string? StockStatus);

public sealed class CreateProductInput
{
    [Required(ErrorMessage = "Ürün kodu gereklidir."), StringLength(64)] public string Sku { get; set; } = "";
    [Required(ErrorMessage = "Ürün adı gereklidir."), StringLength(200)] public string Name { get; set; } = "";
    [StringLength(128)] public string? Barcode { get; set; }
    [Required, StringLength(20)] public string Unit { get; set; } = "Adet";
    public string Kind { get; set; } = "Stock";
    [Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true)] public decimal UnitPrice { get; set; }
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)] public decimal TaxRate { get; set; } = 20;
    public string PriceMode { get; set; } = "TaxInclusive";
    [StringLength(100)] public string? Category { get; set; }
    [StringLength(100)] public string? Brand { get; set; }
    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] public decimal? MinimumStockQuantity { get; set; }
    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] public decimal? InitialStockQuantity { get; set; }
    [Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true)] public decimal? InitialUnitCost { get; set; }
    public DateOnly? InitialStockDate { get; set; }

    // Hidden stock fields must never be sent when switching to a service card.
    public object ToRequest() => new
    {
        Sku = Sku.Trim(), Name = Name.Trim(), Barcode, Unit = Unit.Trim(), Kind, UnitPrice, TaxRate, PriceMode, Category, Brand,
        MinimumStockQuantity = Kind == "Stock" ? MinimumStockQuantity : null,
        InitialStockQuantity = Kind == "Stock" ? InitialStockQuantity : null,
        InitialUnitCost = Kind == "Stock" && InitialStockQuantity > 0 ? InitialUnitCost : null,
        InitialStockDate = Kind == "Stock" && InitialStockQuantity > 0 ? InitialStockDate : null
    };
}
