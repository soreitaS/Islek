using System.ComponentModel.DataAnnotations;
using Islek.Domain.Sales;

namespace Islek.Api.Modules.Sales.Contracts;

public sealed record CalculateSaleLineRequest
{
    [Required]
    [Range(typeof(decimal), "0.0001", "1000000", ParseLimitsInInvariantCulture = true)]
    public decimal? Quantity { get; init; }

    [Required]
    [Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true)]
    public decimal? UnitPrice { get; init; }

    [Required]
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true)]
    public decimal? TaxRate { get; init; }

    [Required]
    [EnumDataType(typeof(PriceMode))]
    public PriceMode? PriceMode { get; init; }
    [EnumDataType(typeof(DiscountKind))]
    public DiscountKind DiscountKind { get; init; } = DiscountKind.None;
    public decimal DiscountValue { get; init; }
}
