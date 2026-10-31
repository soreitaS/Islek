using System.ComponentModel.DataAnnotations;

namespace Islek.Web.Models;

public sealed class ProductChangeInput : IValidatableObject
{
    public string Mode { get; set; } = "edit";
    [Required(ErrorMessage = "Ürün adı gereklidir."), StringLength(200)] public string Name { get; set; } = "";
    [StringLength(100)] public string? Category { get; set; }
    [StringLength(100)] public string? Brand { get; set; }
    [Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true)] public decimal UnitPrice { get; set; }
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)] public decimal TaxRate { get; set; }
    public string PriceMode { get; set; } = "TaxInclusive";
    [StringLength(128)] public string? Barcode { get; set; }
    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] public decimal? MinimumStockQuantity { get; set; }
    [StringLength(500)] public string Reason { get; set; } = "";
    public static ProductChangeInput From(ProductInfo p, string mode) => new()
    {
        Mode = mode, Name = p.Name, Category = p.Category, Brand = p.Brand, UnitPrice = p.UnitPrice,
        TaxRate = p.TaxRate, PriceMode = p.PriceMode, Barcode = p.Barcode, MinimumStockQuantity = p.MinimumStockQuantity
    };
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Mode is "edit" or "status" && string.IsNullOrWhiteSpace(Reason))
            yield return new("Değişiklik nedeni gereklidir.", [nameof(Reason)]);
        if (Mode == "edit" && (decimal.Round(UnitPrice, 4) != UnitPrice || decimal.Round(TaxRate, 2) != TaxRate))
            yield return new("Fiyat en fazla dört, KDV iki ondalıklı olmalıdır.");
        if (Mode == "threshold" && MinimumStockQuantity is { } minimum && decimal.Round(minimum, 4) != minimum)
            yield return new("Minimum stok en fazla dört ondalıklı olmalıdır.", [nameof(MinimumStockQuantity)]);
    }
}

public sealed record ProductSnapshot(string Name, string? Category, string? Brand, decimal UnitPrice, decimal TaxRate, string PriceMode, bool IsActive);
public sealed record ProductChangeEntry(Guid Id, DateTimeOffset CreatedAtUtc, Guid CreatedByUserId, string CreatedByName, string Reason, ProductSnapshot Before, ProductSnapshot After);
public sealed record ProductChanges(int TotalCount, int Offset, int Limit, bool HasMore, List<ProductChangeEntry> Entries);
public sealed record StockHistoryInfo(Guid ProductId, string Sku, string Name, string Unit, DateOnly? From, DateOnly? To,
    decimal OpeningQuantity, decimal IncomingTotal, decimal OutgoingTotal, decimal ClosingQuantity, decimal CurrentQuantity,
    decimal PageOpeningQuantity, int TotalCount, int Offset, int Limit, bool HasMore, List<StockHistoryEntry> Entries);
public sealed record StockHistoryEntry(Guid MovementId, Guid DocumentId, Guid DocumentLineId, string DocumentNumber, string Type,
    DateOnly OperationDate, DateTimeOffset RecordedAtUtc, Guid? PartyId, string? PartyName, string? Reference,
    string? RelatedSaleNumber, Guid CreatedByUserId, string? RecordedBy, decimal Quantity, decimal Incoming, decimal Outgoing, decimal Balance);
