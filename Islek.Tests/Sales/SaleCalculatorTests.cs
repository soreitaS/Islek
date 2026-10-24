using Islek.Domain.Sales;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class SaleCalculatorTests
{
    [Theory]
    [InlineData(2, 100, 20, PriceMode.TaxExclusive, 200, 40, 240)]
    [InlineData(2, 120, 20, PriceMode.TaxInclusive, 200, 40, 240)]
    [InlineData(1, 100, 20, PriceMode.TaxInclusive, 83.33, 16.67, 100)]
    [InlineData(1.5, 10, 10, PriceMode.TaxExclusive, 15, 1.5, 16.5)]
    [InlineData(1, 0, 20, PriceMode.TaxInclusive, 0, 0, 0)]
    [InlineData(1, 19.99, 0, PriceMode.TaxExclusive, 19.99, 0, 19.99)]
    [InlineData(1, 0.05, 10, PriceMode.TaxExclusive, 0.05, 0.01, 0.06)]
    [InlineData(3, 0.335, 20, PriceMode.TaxExclusive, 1.01, 0.20, 1.21)]
    public void Calculates_line_with_explicit_rounding(
        decimal quantity, decimal price, decimal rate, PriceMode mode,
        decimal net, decimal tax, decimal total)
    {
        var result = SaleCalculator.CalculateLine(quantity, price, rate, mode);
        Assert.Equal(new SaleLineAmounts(net, tax, total), result);
        Assert.Equal(result.TotalAmount, result.NetAmount + result.TaxAmount);
    }

    [Theory]
    [InlineData(0, 100, 20, PriceMode.TaxExclusive)]
    [InlineData(-1, 100, 20, PriceMode.TaxExclusive)]
    [InlineData(1, -1, 20, PriceMode.TaxExclusive)]
    [InlineData(1, 100, -1, PriceMode.TaxExclusive)]
    [InlineData(1, 100, 101, PriceMode.TaxExclusive)]
    [InlineData(1, 100, 20, (PriceMode)99)]
    public void Rejects_invalid_sale_input(decimal quantity, decimal price, decimal rate, PriceMode mode)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SaleCalculator.CalculateLine(quantity, price, rate, mode));
    }
}
