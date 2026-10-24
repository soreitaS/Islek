using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Islek.Api.Modules.Sales.Contracts;
using Islek.Domain.Sales;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class CalculateSaleLineRequestTests
{
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    public void Decimal_limits_validate_independently_of_server_culture(string culture)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var request = new CalculateSaleLineRequest
            {
                Quantity = 0.5m,
                UnitPrice = 10.25m,
                TaxRate = 20m,
                PriceMode = PriceMode.TaxInclusive
            };

            Assert.True(IsValid(request));
            Assert.False(IsValid(request with { Quantity = 0 }));
            Assert.False(IsValid(request with { PriceMode = (PriceMode)99 }));
            Assert.False(IsValid(new CalculateSaleLineRequest()));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private static bool IsValid(CalculateSaleLineRequest request) =>
        Validator.TryValidateObject(request, new ValidationContext(request), [], validateAllProperties: true);
}
