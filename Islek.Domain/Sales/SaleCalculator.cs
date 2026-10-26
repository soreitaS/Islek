namespace Islek.Domain.Sales;

/// <summary>TRY için satır bazında, iki ondalık ve AwayFromZero yuvarlama uygular.</summary>
public static class SaleCalculator
{
    public static SaleLineAmounts CalculateLine(
        decimal quantity, decimal unitPrice, decimal taxRate, PriceMode priceMode,
        DiscountKind discountKind = DiscountKind.None, decimal discountValue = 0)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity), "Miktar sıfırdan büyük olmalıdır.");
        if (unitPrice < 0)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Birim fiyat negatif olamaz.");
        if (taxRate is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(taxRate), "Vergi oranı 0 ile 100 arasında olmalıdır.");
        if (!Enum.IsDefined(priceMode))
            throw new ArgumentOutOfRangeException(nameof(priceMode), "Fiyat giriş türü geçersiz.");

        var originalAmount = Round(quantity * unitPrice);
        if (!Enum.IsDefined(discountKind) || discountValue < 0 || decimal.Round(discountValue, 2) != discountValue ||
            (discountKind == DiscountKind.None && discountValue != 0) ||
            (discountKind != DiscountKind.None && discountValue <= 0) ||
            (discountKind == DiscountKind.Percentage && discountValue > 100) ||
            (discountKind == DiscountKind.Amount && discountValue > originalAmount))
            throw new ArgumentException("İskonto en fazla iki ondalıklı olmalıdır. Yüzde 0’dan büyük ve en fazla 100; tutar satır toplamını aşmamalıdır.");
        var discount = discountKind switch {
            DiscountKind.Percentage => Round(originalAmount * discountValue / 100),
            DiscountKind.Amount => discountValue,
            _ => 0
        };
        var amount = originalAmount - discount;
        if (priceMode == PriceMode.TaxInclusive)
        {
            var net = Round(amount / (1 + taxRate / 100));
            return new SaleLineAmounts(net, amount - net, amount, discount, Round(originalAmount / (1 + taxRate / 100)) - net);
        }
        var tax = Round(amount * taxRate / 100);
        return new SaleLineAmounts(amount, tax, amount + tax, discount, discount);
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}
