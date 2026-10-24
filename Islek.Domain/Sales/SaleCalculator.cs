namespace Islek.Domain.Sales;

/// <summary>TRY için satır bazında, iki ondalık ve AwayFromZero yuvarlama uygular.</summary>
public static class SaleCalculator
{
    public static SaleLineAmounts CalculateLine(
        decimal quantity, decimal unitPrice, decimal taxRate, PriceMode priceMode)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Miktar sıfırdan büyük olmalıdır.");
        if (unitPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Birim fiyat negatif olamaz.");
        if (taxRate is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(taxRate), "Vergi oranı 0 ile 100 arasında olmalıdır.");
        if (!Enum.IsDefined(priceMode))
            throw new ArgumentOutOfRangeException(nameof(priceMode), "Fiyat giriş türü geçersiz.");

        var amount = Round(quantity * unitPrice);
        if (priceMode == PriceMode.TaxInclusive)
        {
            var net = Round(amount / (1 + taxRate / 100));
            return new SaleLineAmounts(net, amount - net, amount);
        }

        var tax = Round(amount * taxRate / 100);
        return new SaleLineAmounts(amount, tax, amount + tax);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
