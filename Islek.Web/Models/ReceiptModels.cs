using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record ReceiptLineRequest(Guid ProductId, decimal Quantity, [property: JsonRequired] decimal UnitPrice,
    [property: JsonRequired] decimal TaxRate, string PriceMode);
public sealed record ReceiptRequest(Guid SupplierId, DateOnly OperationDate, List<ReceiptLineRequest> Lines, string? Reference = null);
public sealed record ReceiptLineInfo(Guid Id, Guid ProductId, int Position, string Sku, string Name, string Unit,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, string PriceMode, decimal NetAmount, decimal TaxAmount, decimal TotalAmount);
public sealed record ReceiptInfo(Guid Id, string Number, Guid SupplierId, string SupplierCode, string SupplierName, DateOnly OperationDate,
    string? Reference, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, DateTimeOffset CreatedAtUtc, List<ReceiptLineInfo> Lines,
    decimal PaidAmount, decimal RemainingAmount, decimal ReturnedAmount, decimal AdjustedTotalAmount, decimal RefundDueAmount, decimal RefundedAmount, decimal NetPaidAmount);
public sealed record ReceiptMoneyInfo(Guid Id, string Number, decimal Amount, string Method, DateOnly OperationDate,
    string? Reference, Guid? AccountId, string? AccountCode, string? AccountName, string? CreatedByName = null, DateTimeOffset? CreatedAtUtc = null);
public sealed record ReceiptPayments(List<ReceiptMoneyInfo> Payments, decimal RemainingAmount);
public sealed record ReceiptRefunds(List<ReceiptMoneyInfo> Refunds, decimal RefundDueAmount, DateOnly MinimumRefundDate);
public sealed record ReceiptReturnLine(string Sku, string Name, decimal Quantity, string Unit, decimal TotalAmount);
public sealed record ReceiptReturnInfo(Guid Id, string Number, DateOnly OperationDate, string Reason, decimal TotalAmount, List<ReceiptReturnLine> Lines);
public sealed record ReceiptReturns(List<ReceiptReturnInfo> Returns, List<PurchaseReturnableLine> ReturnableLines);
public sealed record ReceiptPendingLabel(Guid ProductId, string Sku, string Name, string Unit);
public sealed record PendingReceipt(Guid Key, JsonElement Payload, string? SupplierName = null, List<ReceiptPendingLabel>? Labels = null)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed class ReceiptLineInput
{
    public Guid Key { get; } = Guid.NewGuid();
    public Guid? ProductId { get; set; }
    public decimal? Quantity { get; set; } = 1;
    public decimal? UnitPrice { get; set; }
    public decimal? TaxRate { get; set; } = 20;
    public string PriceMode { get; set; } = "TaxExclusive";
    // Purchase and sale lines use the same tax rounding, with no purchase discount.
    public SalePreview? Preview() => new SaleLineInput { Quantity = Quantity, UnitPrice = UnitPrice, TaxRate = TaxRate, PriceMode = PriceMode }.Preview();
    public ReceiptLineRequest ToRequest() => new(ProductId!.Value, Quantity!.Value, UnitPrice!.Value, TaxRate!.Value, PriceMode);
}
public sealed class ReceiptInput : IValidatableObject
{
    [Required(ErrorMessage = "Tedarikçi seçin.")] public Guid? SupplierId { get; set; }
    [Required(ErrorMessage = "İşlem tarihini girin.")] public DateOnly? OperationDate { get; set; }
    [StringLength(200, ErrorMessage = "Belge / irsaliye no en fazla 200 karakter olabilir.")] public string? Reference { get; set; }
    public List<ReceiptLineInput> Lines { get; } = [new()];
    public List<ProductInfo> Products { get; set; } = [];
    public List<PartyInfo> Suppliers { get; set; } = [];
    public SalePreview? Preview => Lines.Count > 0 && Lines.All(x => x.Preview() is not null)
        ? new(Lines.Sum(x => x.Preview()!.Net), Lines.Sum(x => x.Preview()!.Tax), Lines.Sum(x => x.Preview()!.Total), 0) : null;
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!Suppliers.Any(x => x.Id == SupplierId && x.IsSupplier && !x.IsGeneralCustomer)) yield return new("Geçerli tedarikçi seçin.");
        if (OperationDate is { } date && (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31))) yield return new("İşlem tarihi 2000–2100 arasında olmalıdır.");
        if (Lines.Count is < 1 or > 100) yield return new("1–100 ürün satırı girin.");
        foreach (var line in Lines)
        {
            if (!Products.Any(x => x.Id == line.ProductId && x.IsActive && x.Kind == "Stock")) yield return new("Her satırda aktif stok ürünü seçin; hizmetler stoğa girmez.");
            if (line.Preview() is null) yield return new("Pozitif miktar (en fazla 1.000.000), geçerli alış fiyatı (0–1.000.000.000 TL) ve KDV (%0–100) girin. Miktar/fiyat dört, KDV iki ondalıklı olabilir.");
        }
    }
    public ReceiptRequest ToRequest() => new(SupplierId!.Value, OperationDate!.Value, Lines.Select(x => x.ToRequest()).ToList(), PartyContactInput.Optional(Reference));
}
