using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Returns;
using Islek.Domain.Sales;
using Xunit;

namespace Islek.Tests.Returns;

public sealed class SaleReturnDomainTests
{
    [Theory]
    [InlineData(PriceMode.TaxInclusive)]
    [InlineData(PriceMode.TaxExclusive)]
    public void Partial_returns_allocate_original_cents_and_final_return_reverses_exact_original_totals(PriceMode mode)
    {
        var tenant = Guid.NewGuid(); var product = new Product(Guid.NewGuid(), tenant, "P", "Ürün");
        var sale = new Sale(Guid.NewGuid(), tenant, Guid.NewGuid(), new Party(Guid.NewGuid(), tenant, "C", "Cari", true, false), new(2026, 10, 19), 1, new string('A', 64), null);
        var original = sale.AddLine(product, new(product.Id, 3, 0.3333m, 20, mode), 0.11111111m, 0.33m);
        var previous = new ReturnedLineAmounts(0, 0, 0, 0);
        for (var i = 1; i <= 3; i++)
        {
            var document = new SaleReturn(Guid.NewGuid(), tenant, sale.CreatedByUserId, sale, sale.OperationDate, i, "Test", new string('A', 64));
            var line = document.AddLine(original, 1, previous);
            Assert.True(line.NetAmount >= 0 && line.TaxAmount >= 0 && line.NetCost >= 0);
            Assert.Equal(original.UnitCost, line.UnitCost); Assert.Equal(original.UnitPrice, line.UnitPrice);
            previous = new(previous.Quantity + line.Quantity, previous.NetAmount + line.NetAmount, previous.TaxAmount + line.TaxAmount, previous.NetCost + line.NetCost);
        }
        Assert.Equal(original.NetAmount, previous.NetAmount); Assert.Equal(original.TaxAmount, previous.TaxAmount); Assert.Equal(original.NetCost, previous.NetCost);
        var invalid = new SaleReturn(Guid.NewGuid(), tenant, sale.CreatedByUserId, sale, sale.OperationDate, 4, "Test", new string('A', 64));
        Assert.Throws<ArgumentException>(() => invalid.AddLine(original, 0.0001m, previous));
        Assert.Throws<ArgumentException>(() => new SaleReturn(Guid.NewGuid(), tenant, sale.CreatedByUserId, sale, sale.OperationDate.AddDays(-1), 1, "Test", new string('A', 64)));
    }
}
