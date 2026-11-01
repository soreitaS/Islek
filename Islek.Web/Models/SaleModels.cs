using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record SaleLineInfo(Guid Id, Guid ProductId, int Position, string Sku, string Name, string Unit, string Kind,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, string PriceMode, decimal NetAmount, decimal TaxAmount, decimal TotalAmount,
    string DiscountKind, decimal DiscountValue, decimal DiscountAmount, decimal DiscountNetAmount, string? DiscountReason);
public sealed record SaleInfo(Guid Id, string Number, Guid CustomerId, string CustomerCode, string CustomerName, DateOnly OperationDate,
    string? Reference, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, Guid CreatedByUserId, DateTimeOffset CreatedAtUtc,
    List<SaleLineInfo> Lines, decimal PaidAmount, decimal RemainingAmount, decimal ReturnedAmount, decimal AdjustedTotalAmount,
    decimal RefundDueAmount, decimal RefundedAmount, decimal NetPaidAmount, DateOnly? DueDate, string? CustomerPhone, bool PaidAtCheckout);
public sealed record SaleLineRequest(Guid ProductId, decimal Quantity, decimal UnitPrice, decimal TaxRate, string PriceMode,
    string DiscountKind = "None", decimal DiscountValue = 0, string? DiscountReason = null);
public sealed record CheckoutPayment(Guid AccountId, string Method);
public sealed record CheckoutPaymentPart(Guid AccountId, string Method, decimal Amount);
public sealed record SaleRequest(Guid CustomerId, DateOnly OperationDate, List<SaleLineRequest> Lines, string? Reference,
    DateOnly? DueDate, bool UseGeneralCustomer, CheckoutPayment? ImmediatePayment, List<CheckoutPaymentPart>? ImmediatePayments);
public sealed record PendingSale(Guid Key, SaleRequest Payload, string? CustomerName = null, Guid? DraftId = null)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed record SalePreview(decimal Net, decimal Tax, decimal Total, decimal Discount);
public sealed class SaleLineInput
{
    public int PriceMemoryRevision { get; set; }
    public Dictionary<string, string>? DraftValues { get; init; }
    public string? DraftCatalog { get; set; }
    public Guid Key { get; } = Guid.NewGuid();
    public Guid? ProductId { get; set; }
    public decimal? Quantity { get; set; } = 1;
    public decimal? UnitPrice { get; set; }
    public decimal? TaxRate { get; set; } = 20;
    public string PriceMode { get; set; } = "TaxInclusive";
    public string DiscountKind { get; set; } = "None";
    public decimal? DiscountValue { get; set; }
    public string? DiscountReason { get; set; }
    public SalePreview? Preview()
    {
        // Bound values before multiplication; a pasted invalid value must not overflow the preview.
        if (Quantity is not (> 0 and <= 1000000) || UnitPrice is not (>= 0 and <= 1000000000) || TaxRate is not (>= 0 and <= 100) ||
            decimal.Round(Quantity.Value, 4) != Quantity || decimal.Round(UnitPrice.Value, 4) != UnitPrice || decimal.Round(TaxRate.Value, 2) != TaxRate ||
            PriceMode is not ("TaxInclusive" or "TaxExclusive")) return null;
        var original = Round(Quantity.Value * UnitPrice.Value);
        var value = DiscountKind == "None" ? 0 : DiscountValue;
        if (value is null or < 0 || value > original && DiscountKind == "Amount" ||
            DiscountKind is not ("None" or "Percentage" or "Amount") || DiscountKind != "None" && value <= 0 ||
            DiscountKind == "Percentage" && value > 100 || decimal.Round(value.Value, 2) != value) return null;
        var discount = DiscountKind == "Percentage" ? Round(original * value.Value / 100) : value.Value;
        var amount = original - discount;
        var net = PriceMode == "TaxInclusive" ? Round(amount / (1 + TaxRate.Value / 100)) : amount;
        var tax = PriceMode == "TaxInclusive" ? amount - net : Round(amount * TaxRate.Value / 100);
        return new(net, tax, net + tax, discount);
    }
    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    public SaleLineRequest ToRequest() => new(ProductId!.Value, Quantity!.Value, UnitPrice!.Value, TaxRate!.Value, PriceMode,
        DiscountKind, DiscountKind == "None" ? 0 : DiscountValue!.Value, DiscountKind == "None" ? null : PartyContactInput.Optional(DiscountReason));
}
public sealed class SalePaymentInput
{
    public string? DraftAmount { get; init; }
    public Guid Key { get; } = Guid.NewGuid();
    public string Method { get; set; } = "Cash";
    public Guid? AccountId { get; set; }
    public decimal? Amount { get; set; }
    public string AccountKind => Method switch { "Cash" => "Cash", "Card" => "Pos", "Bank" => "Bank", _ => "" };
}
public sealed class SaleInput : IValidatableObject
{
    [Required(ErrorMessage = "Müşteri seçin.")] public string Customer { get; set; } = "";
    public string Settlement { get; set; } = "Credit";
    [Required(ErrorMessage = "İşlem tarihi gereklidir.")] public DateOnly? OperationDate { get; set; }
    public DateOnly? DueDate { get; set; }
    [StringLength(200)] public string? Reference { get; set; }
    public List<SaleLineInput> Lines { get; } = [new()];
    public bool Split { get; set; }
    public List<SalePaymentInput> Payments { get; } = [new()];
    public MembershipInfo Membership { get; init; } = default!;
    public List<ProductInfo> Products { get; init; } = [];
    public List<CollectionAccount> Accounts { get; init; } = [];
    public bool CanCollect => Membership.IsOwner || Membership.CanCollectPayments;
    public bool CanCredit => Membership.IsOwner || Membership.CanSellOnCredit;
    public bool CanPrice => Membership.IsOwner || Membership.CanChangeSalePrices;
    public decimal DiscountLimit => Membership.IsOwner ? 100 : Membership.MaxDiscountPercent;
    public SalePreview? Preview => Lines.Count > 0 && Lines.All(x => x.Preview() is not null)
        ? new(Lines.Sum(x => x.Preview()!.Net), Lines.Sum(x => x.Preview()!.Tax), Lines.Sum(x => x.Preview()!.Total), Lines.Sum(x => x.Preview()!.Discount)) : null;
    public IEnumerable<CollectionAccount> EligibleAccounts(SalePaymentInput part) => Accounts.Where(x => x.Kind == part.AccountKind);
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Customer != "general" && (!Guid.TryParse(Customer, out var id) || id == Guid.Empty)) yield return new("Geçerli müşteri seçin.");
        if (Settlement is not ("Credit" or "Immediate") || Settlement == "Credit" && (!CanCredit || Customer == "general") || Settlement == "Immediate" && !CanCollect) yield return new("Satış şekli için yetkiniz veya müşteri seçiminiz uygun değil.");
        if (OperationDate is { } date && (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31))) yield return new("İşlem tarihi 2000–2100 arasında olmalıdır.");
        if (Settlement == "Credit" && DueDate is { } due && (due < OperationDate || due > new DateOnly(2100, 12, 31))) yield return new("Vade tarihi satış tarihinden önce veya 2100 yılından sonra olamaz.");
        if (Lines.Count is < 1 or > 100) yield return new("1–100 satış satırı girin.");
        foreach (var line in Lines)
        {
            var product = Products.FirstOrDefault(x => x.Id == line.ProductId && x.IsActive);
            var preview = line.Preview();
            if (product is null || preview is null) { yield return new("Her satırda aktif ürün, pozitif miktar ve geçerli fiyat/KDV/iskonto girin. Miktar/fiyat dört, KDV/iskonto iki ondalıklı olmalıdır."); continue; }
            if (!CanPrice && (line.UnitPrice != product.UnitPrice || line.TaxRate != product.TaxRate || line.PriceMode != product.PriceMode)) yield return new("Kart fiyatı ve KDV bilgilerini değiştirme yetkiniz yok.");
            if (line.DiscountKind != "None" && string.IsNullOrWhiteSpace(line.DiscountReason)) yield return new("İskontolu satırda iskonto nedeni zorunludur.");
            if (line.DiscountReason?.Length > 500 || line.DiscountKind == "Percentage" && line.DiscountValue > DiscountLimit ||
                line.DiscountKind == "Amount" && line.DiscountValue * 100 > decimal.Round(line.Quantity!.Value * line.UnitPrice!.Value, 2, MidpointRounding.AwayFromZero) * DiscountLimit) yield return new("İskonto yetki sınırını aşamaz; neden en fazla 500 karakter olmalıdır.");
        }
        if (Settlement == "Immediate")
        {
            if (Preview is not { Total: > 0 }) yield return new("Peşin satış toplamı sıfırdan büyük olmalıdır.");
            var parts = Split ? Payments : Payments.Take(1).ToList();
            if (parts.Count is < 1 or > 10) yield return new("1–10 ödeme satırı girin.");
            foreach (var part in parts)
            {
                var account = EligibleAccounts(part).FirstOrDefault(x => x.Id == part.AccountId);
                if (account is null || OperationDate < account.OpeningDate) yield return new("Yönteme uygun hesap seçin; işlem tarihi hesap açılışından önce olamaz.");
                if (Split && (part.Amount is not (> 0 and <= 1000000000) || decimal.Round(part.Amount.Value, 2) != part.Amount)) yield return new("Ödeme tutarı pozitif, en fazla 1.000.000.000 TL ve iki ondalıklı olmalıdır.");
            }
            if (Split && parts.Sum(x => x.Amount is > 0 and <= 1000000000 ? x.Amount.Value : 0) != Preview?.Total) yield return new("Ödeme toplamı indirimli satış tutarına eşit olmalıdır.");
        }
    }
    public SaleRequest ToRequest() => new(Customer == "general" ? Guid.Empty : Guid.Parse(Customer), OperationDate!.Value,
        Lines.Select(x => x.ToRequest()).ToList(), PartyContactInput.Optional(Reference), Settlement == "Credit" ? DueDate : null, Customer == "general",
        Settlement == "Immediate" && !Split ? new(Payments[0].AccountId!.Value, Payments[0].Method) : null,
        Settlement == "Immediate" && Split ? Payments.Select(x => new CheckoutPaymentPart(x.AccountId!.Value, x.Method, x.Amount!.Value)).ToList() : null);
}
