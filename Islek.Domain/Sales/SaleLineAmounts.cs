namespace Islek.Domain.Sales;

public sealed record SaleLineAmounts(decimal NetAmount, decimal TaxAmount, decimal TotalAmount, decimal DiscountAmount = 0, decimal DiscountNetAmount = 0);
