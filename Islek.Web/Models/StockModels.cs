using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record StockCountState(Guid ProductId, string Sku, string Name, string Unit, decimal SystemQuantity, long ExpectedRevision, DateOnly MinimumDate, bool RequiresUnitCost);
public sealed record StockCountRequest(decimal ExpectedQuantity, long ExpectedRevision, decimal CountedQuantity, DateOnly OperationDate, string Reason, decimal? InitialUnitCost);
public sealed record StockCountResult(Guid Id, string Number, Guid ProductId, string Sku, string Name, string Unit, decimal SystemQuantity, decimal CountedQuantity, decimal Difference, string Reason, DateOnly OperationDate, Guid CreatedByUserId, string CreatedByName, DateTimeOffset CreatedAtUtc);
public sealed record PendingStockCount(Guid Key, Guid ProductId, string? Sku, string? Name, StockCountRequest Payload)
{
    public string? ProductName { get; init; }
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed class StockCountInput : IValidatableObject
{
    [Required(ErrorMessage = "Sayılan miktarı girin."), Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)] public decimal? CountedQuantity { get; set; }
    [Required(ErrorMessage = "Sayım tarihi gereklidir.")] public DateOnly? OperationDate { get; set; }
    [Required(ErrorMessage = "Sayım / düzeltme nedeni gereklidir."), StringLength(500)] public string Reason { get; set; } = "";
    [Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true)] public decimal? InitialUnitCost { get; set; }
    public bool RequiresUnitCost { get; set; }
    public DateOnly MinimumDate { get; set; }
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (CountedQuantity is { } quantity && decimal.Round(quantity, 4) != quantity) yield return new("Sayılan miktar en fazla dört ondalıklı olmalıdır.");
        if (OperationDate is { } date && (date < MinimumDate || date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31))) yield return new("Sayım tarihi son stok işleminden önce olamaz; tarih 2000–2100 arasında olmalıdır.");
        if (RequiresUnitCost && CountedQuantity > 0 && (InitialUnitCost is null || decimal.Round(InitialUnitCost.Value, 4) != InitialUnitCost)) yield return new("Stoğu sıfır olan ürüne giriş için en fazla dört ondalıklı KDV hariç birim maliyet girin.");
    }
}
public sealed record StockAlertInfo(Guid ProductId, string Sku, string Name, string Unit, decimal StockQuantity, decimal? MinimumStockQuantity, string Status, decimal? ReplenishmentQuantity);
public sealed record StockAlertsInfo(string Filter, int LowCount, int OutOfStockCount, int TotalCount, int Offset, int Limit, bool HasMore, List<StockAlertInfo> Entries);
