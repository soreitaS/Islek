using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record CollectionOpenItem(string Kind, Guid Id, string Number, DateOnly OperationDate, decimal RemainingAmount);
public sealed record CollectionOpenPage(int TotalCount, decimal TotalAmount, int Offset, int Limit, bool HasMore, List<CollectionOpenItem> Entries);
public sealed record CollectionAccount(Guid Id, string Code, string Name, string Kind, DateOnly OpeningDate);
public sealed record CollectionAccountPage(List<CollectionAccount> Entries, int Offset, int Limit, bool HasMore);
public sealed record CollectionReceipt(Guid Id, string Number, Guid CustomerId, string CustomerName, Guid AccountId, string AccountCode,
    decimal Amount, string Method, DateOnly OperationDate, string? Reference, Guid CreatedByUserId, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record CollectionLineReceipt(Guid Id, string Kind, Guid TargetId, string DocumentNumber, decimal Amount, Guid? SalePaymentId);
public sealed record CollectionDetail(CollectionReceipt Collection, List<CollectionLineReceipt> Allocations);
public sealed record CollectionHistory(int TotalCount, int Offset, int Limit, bool HasMore, List<CollectionReceipt> Entries);
public sealed record CollectionPart(string Kind, Guid Id, decimal Amount);
public sealed record CollectionRequest(Guid AccountId, decimal Amount, string Method, DateOnly OperationDate, List<CollectionPart> Allocations, string? Reference);
public sealed record PendingCollection(Guid Key, Guid CustomerId, string CustomerName, CollectionRequest Payload)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed class CollectionAllocationInput(CollectionOpenItem item)
{
    public CollectionOpenItem Item { get; } = item;
    public decimal? Amount { get; set; }
}
public sealed class CollectionInput : IValidatableObject
{
    [Required(ErrorMessage = "Toplam tahsilatı girin."), Range(typeof(decimal), "0.01", "1000000000", ParseLimitsInInvariantCulture = true)] public decimal? Amount { get; set; }
    public string Method { get; set; } = "Cash";
    [Required(ErrorMessage = "Tahsilat hesabını seçin.")] public Guid? AccountId { get; set; }
    [Required(ErrorMessage = "Tahsilat tarihini girin.")] public DateOnly? OperationDate { get; set; }
    [StringLength(200)] public string? Reference { get; set; }
    public List<CollectionAllocationInput> Rows { get; init; } = [];
    public List<CollectionAccount> Accounts { get; init; } = [];
    // Keep the preview safe even before browser/form validation rejects pasted values.
    public decimal Allocated => Rows.Sum(x => x.Amount is >= 0 and <= 1000000000 ? x.Amount.Value : 0);
    public bool HasValidAmounts => (Amount is null || Amount is >= 0 and <= 1000000000) &&
        Rows.All(x => x.Amount is null || x.Amount is >= 0 and <= 1000000000);
    public string AccountKind => Method switch { "Cash" => "Cash", "Card" => "Pos", "Bank" => "Bank", _ => "" };
    public IEnumerable<CollectionAccount> EligibleAccounts => Accounts.Where(x => x.Kind == AccountKind);
    public DateOnly MinimumDate => Rows.Where(x => x.Amount > 0).Select(x => x.Item.OperationDate)
        .Append(EligibleAccounts.FirstOrDefault(x => x.Id == AccountId)?.OpeningDate ?? new DateOnly(2000, 1, 1)).Max();
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Amount is { } amount && decimal.Round(amount, 2) != amount) yield return new("Tahsilat tutarı en fazla iki ondalıklı olmalıdır.");
        if (!EligibleAccounts.Any(x => x.Id == AccountId)) yield return new("Tahsilat yöntemine uygun bir hesap seçin.");
        if (OperationDate is { } date && (date < MinimumDate || date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31))) yield return new("Tahsilat tarihi hesap açılışından veya seçilen belgelerden önce olamaz; 2000–2100 arasında olmalıdır.");
        if (Rows.Any(x => x.Amount is { } value && (value is < 0 or > 1000000000 || value > x.Item.RemainingAmount || decimal.Round(value, 2) != value))) yield return new("Kalem tutarları kalan borcu ve 1.000.000.000 TL’yi aşmamalı, en fazla iki ondalıklı olmalıdır.");
        var selected = Rows.Count(x => x.Amount > 0);
        if (selected is < 1 or > 100 || Allocated != Amount) yield return new("1–100 kalem seçin ve dağıtım toplamını tahsilata eşitleyin.");
    }
}
