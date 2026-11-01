namespace Islek.Web.Models;

public sealed record LastCustomerPrice(Guid SaleId, string SaleNumber, DateOnly OperationDate, int Position,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, string PriceMode, decimal DiscountAmount,
    decimal EffectiveUnitPrice, decimal NetUnitPrice, decimal GrossUnitPrice, bool CanApplyEffectiveUnitPrice, bool IsApproximate);
public sealed record CustomerPriceMemory(Guid CustomerId, Guid ProductId, DateOnly AsOfDate, LastCustomerPrice? LastSale);
public sealed record RepeatProduct(Guid Id, string Sku, string Name, string Unit, string Kind, bool IsActive,
    decimal UnitPrice, decimal TaxRate, string PriceMode, decimal? StockQuantity);
public sealed record RepeatSaleLine(Guid ProductId, string OriginalSku, string OriginalName, string OriginalUnit,
    string OriginalKind, decimal Quantity, RepeatProduct? CurrentProduct);
public sealed record RepeatSaleTemplate(Guid SourceSaleId, string SourceNumber, DateOnly SourceDate,
    Guid CustomerId, string CustomerName, bool IsGeneralCustomer, bool CustomerAvailable, List<RepeatSaleLine> Lines);
