using System.Globalization;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Sales;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class SaleDomainTests
{
    [Theory]
    [InlineData("0", "120", "20")]
    [InlineData("-1", "120", "20")]
    [InlineData("1000001", "120", "20")]
    [InlineData("1.00001", "120", "20")]
    [InlineData("1", "120.00001", "20")]
    [InlineData("1", "-1", "20")]
    [InlineData("1", "120", "20.001")]
    [InlineData("1", "120", "101")]
    public void Invalid_sale_amounts_are_rejected_before_posting(string quantity, string price, string tax)
    {
        var tenant = Guid.NewGuid(); var customer = new Party(Guid.NewGuid(), tenant, "C-01", "Müşteri", true, false);
        var product = new Product(Guid.NewGuid(), tenant, "P-1", "Ürün");
        var sale = new Sale(Guid.NewGuid(), tenant, Guid.NewGuid(), customer, new DateOnly(2026, 10, 18), 1, new string('A', 64), null);
        static decimal Parse(string value) => decimal.Parse(value, CultureInfo.InvariantCulture);
        Assert.ThrowsAny<ArgumentException>(() => sale.AddLine(product, new(product.Id, Parse(quantity), Parse(price), Parse(tax), PriceMode.TaxInclusive), 10, 10));
        Assert.Empty(sale.Lines); Assert.Equal(0, sale.TotalAmount);
    }
}
