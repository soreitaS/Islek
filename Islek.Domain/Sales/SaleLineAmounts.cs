namespace Islek.Domain.Sales;

public sealed record SaleLineAmounts(decimal NetAmount, decimal TaxAmount, decimal TotalAmount);
