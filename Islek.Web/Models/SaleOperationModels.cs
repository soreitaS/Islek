using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record SaleMoneyRequest(decimal Amount, string Method, DateOnly OperationDate, string? Reference, Guid? AccountId);
public sealed record SaleReturnPart(Guid SaleLineId, decimal Quantity);
public sealed record SaleReturnRequest(DateOnly OperationDate, string Reason, List<SaleReturnPart> Lines);
public sealed record SaleMoneyReceipt(Guid Id, string Number, Guid SaleId, decimal Amount, string Method, DateOnly OperationDate,
    string? Reference, Guid? AccountId, string? AccountCode, string? AccountName, Guid? CollectionId);
public sealed record SalePaymentsInfo(decimal RemainingAmount, List<SaleMoneyReceipt> Payments);
public sealed record SaleRefundsInfo(decimal RefundDueAmount, DateOnly MinimumRefundDate, List<SaleMoneyReceipt> Refunds);
public sealed record SaleReturnLineInfo(Guid SaleLineId, string Sku, string Name, string Unit, decimal Quantity, decimal TotalAmount);
public sealed record SaleReturnInfo(Guid Id, string Number, DateOnly OperationDate, string Reason, decimal TotalAmount, List<SaleReturnLineInfo> Lines);
public sealed record SaleReturnableLine(Guid SaleLineId, decimal ReturnedQuantity, decimal ReturnableQuantity);
public sealed record SaleReturnsInfo(List<SaleReturnInfo> Returns, List<SaleReturnableLine> ReturnableLines);
public sealed record PendingSaleOperation(Guid Key, Guid SaleId, JsonElement Payload, string? SaleNumber = null, string? CustomerName = null, string? AccountName = null)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed class SaleReturnInput(SaleLineInfo line, decimal available)
{
    public SaleLineInfo Line { get; } = line;
    public decimal Available { get; } = available;
    public decimal? Quantity { get; set; } = 0;
}
public sealed class SaleOperationInput : IValidatableObject
{
    public bool IsReturn { get; init; }
    public decimal Limit { get; init; }
    public DateOnly MinimumDate { get; init; }
    public List<CollectionAccount> Accounts { get; init; } = [];
    public List<SaleReturnInput> Lines { get; init; } = [];
    public decimal? Amount { get; set; }
    public string Method { get; set; } = "Cash";
    public Guid? AccountId { get; set; }
    [Required(ErrorMessage = "İşlem tarihini girin.")] public DateOnly? OperationDate { get; set; }
    [StringLength(200, ErrorMessage = "Açıklama en fazla 200 karakter olabilir.")] public string? Reference { get; set; }
    public string? Reason { get; set; }
    public string AccountKind => Method switch { "Cash" => "Cash", "Card" => "Pos", "Bank" => "Bank", _ => "" };
    public IEnumerable<CollectionAccount> EligibleAccounts => Accounts.Where(x => x.Kind == AccountKind);
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (OperationDate < MinimumDate || OperationDate > new DateOnly(2100, 12, 31)) yield return new("İşlem tarihi izin verilen tarih aralığında olmalıdır.");
        if (IsReturn)
        {
            if (string.IsNullOrWhiteSpace(Reason) || Reason.Trim().Length > 500) yield return new("En fazla 500 karakterlik iade nedeni girin.");
            if (!Lines.Any(x => x.Quantity > 0)) yield return new("En az bir satırda iade miktarı girin.");
            if (Lines.Any(x => x.Quantity is null or < 0 || x.Quantity > x.Available || decimal.Round(x.Quantity ?? 0, 4) != x.Quantity))
                yield return new("İade miktarı sıfır ile iade edilebilir miktar arasında ve en fazla dört ondalıklı olmalıdır.");
        }
        else
        {
            if (Amount is not (> 0 and <= 1000000000) || Amount > Limit || decimal.Round(Amount ?? 0, 2) != Amount)
                yield return new("Tutar pozitif, güncel kalan tutarı aşmayan, en fazla 1.000.000.000 TL ve iki ondalıklı olmalıdır.");
            var account = EligibleAccounts.FirstOrDefault(x => x.Id == AccountId);
            if (account is null || OperationDate < account.OpeningDate) yield return new("Yönteme uygun hesap seçin; tarih hesap açılışından önce olamaz.");
        }
    }
    public object ToRequest() => IsReturn
        ? new SaleReturnRequest(OperationDate!.Value, Reason!.Trim(), Lines.Where(x => x.Quantity > 0).Select(x => new SaleReturnPart(x.Line.Id, x.Quantity!.Value)).ToList())
        : new SaleMoneyRequest(Amount!.Value, Method, OperationDate!.Value, PartyContactInput.Optional(Reference), AccountId);
}
