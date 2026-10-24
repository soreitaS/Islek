using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Xunit;

namespace Islek.Tests.Purchasing;

public sealed class GoodsReceiptDomainTests
{
    private readonly Guid _tenant = Guid.NewGuid();
    private GoodsReceipt Create(Product product, params ReceiptLineInput[] lines) => new(Guid.NewGuid(), _tenant,
        Guid.NewGuid(), new Party(Guid.NewGuid(), _tenant, "TED-01", "Tedarikçi", false, true),
        new DateOnly(2026, 10, 18), 1, new string('A', 64), null, lines.Select(x => (product, x)).ToArray());

    [Theory]
    [InlineData("0", "100", "20")]
    [InlineData("1.00001", "100", "20")]
    [InlineData("1", "100.00001", "20")]
    [InlineData("1", "100", "20.001")]
    [InlineData("1", "100", "101")]
    [InlineData("1", "-1", "20")]
    public void Invalid_quantity_price_or_tax_is_rejected(string quantity, string price, string tax)
    {
        var product = new Product(Guid.NewGuid(), _tenant, "P-1", "Ürün");
        static decimal Parse(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.ThrowsAny<ArgumentException>(() => Create(product, new ReceiptLineInput(product.Id, Parse(quantity), Parse(price), Parse(tax), PriceMode.TaxExclusive)));
    }

    [Fact]
    public void Service_cannot_generate_stock()
    {
        var product = new Product(Guid.NewGuid(), _tenant, "S-1", "Hizmet", kind: ProductKind.Service);
        Assert.Throws<ArgumentException>(() => Create(product, new ReceiptLineInput(product.Id, 1, 100, 20, PriceMode.TaxExclusive)));
    }

    [Fact]
    public void Multiple_prices_for_same_product_round_per_line_and_totals_are_sum_of_lines()
    {
        var product = new Product(Guid.NewGuid(), _tenant, "P-1", "Ürün");
        var receipt = Create(product, new ReceiptLineInput(product.Id, 0.5m, 0.01m, 20, PriceMode.TaxExclusive),
            new ReceiptLineInput(product.Id, 2, 120, 20, PriceMode.TaxInclusive));
        Assert.Equal(200.01m, receipt.NetAmount); Assert.Equal(40, receipt.TaxAmount); Assert.Equal(240.01m, receipt.TotalAmount);
        Assert.Equal(2.5m, receipt.Lines.Sum(x => new StockMovement(x).Quantity));
        Assert.Equal(-240.01m, new PartyMovement(receipt).Amount);
    }
}
