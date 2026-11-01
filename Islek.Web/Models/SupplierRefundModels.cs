using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record SupplierRefundRequest(decimal Amount, string Method, DateOnly OperationDate, string? Reference, Guid? AccountId);
public sealed record SupplierRefundResult(Guid Id, Guid ReceiptId);
public sealed record PendingSupplierRefund(Guid Key, Guid ReceiptId, JsonElement Payload, string? ReceiptNumber = null,
    string? SupplierName = null, string? AccountName = null)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed class SupplierRefundInput : IValidatableObject
{
    public decimal RefundDueAmount { get; init; }
    public DateOnly SourceMinimumDate { get; init; }
    public List<CollectionAccount> Accounts { get; init; } = [];
    public decimal? Amount { get; set; }
    public string Method { get; set; } = "Cash";
    public Guid? AccountId { get; set; }
    [Required(ErrorMessage = "İade tarihini girin.")] public DateOnly? OperationDate { get; set; }
    [StringLength(200, ErrorMessage = "Açıklama en fazla 200 karakter olabilir.")] public string? Reference { get; set; }
    public IEnumerable<CollectionAccount> EligibleAccounts => Accounts.Where(x => x.Kind == (Method == "Cash" ? "Cash" : "Bank"));
    public DateOnly MinimumDate => EligibleAccounts.FirstOrDefault(x => x.Id == AccountId)?.OpeningDate is { } date && date > SourceMinimumDate ? date : SourceMinimumDate;
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Amount is not (> 0 and <= 1000000000) || Amount > RefundDueAmount || decimal.Round(Amount ?? 0, 2) != Amount)
            yield return new("İade pozitif, geri alınacak tutarı aşmayan, en fazla 1.000.000.000 TL ve iki ondalıklı olmalıdır.");
        if (Method is not ("Cash" or "Bank") || !EligibleAccounts.Any(x => x.Id == AccountId)) yield return new("İade yöntemine uygun hesap seçin.");
        if (OperationDate < MinimumDate || OperationDate > new DateOnly(2100, 12, 31)) yield return new("İade tarihi kaynak iade/ödeme veya hesap açılışından önce veya 2100 yılından sonra olamaz.");
    }
    public SupplierRefundRequest ToRequest() => new(Amount!.Value, Method, OperationDate!.Value, PartyContactInput.Optional(Reference), AccountId);
}
