using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record PartyOpeningEntry(Guid Id, Guid PartyId, string Number, string Side, decimal Balance,
    decimal MovementAmount, DateOnly OperationDate, int Revision, string Reason, Guid CreatedByUserId,
    string CreatedByName, DateTimeOffset RecordedAt);
public sealed record PartyOpeningState(Guid PartyId, PartyOpeningEntry? Customer, PartyOpeningEntry? Supplier,
    int TotalCount, int Offset, int Limit, bool HasMore, List<PartyOpeningEntry> Entries);
public sealed record PartyOpeningRequest(string Side, decimal Balance, DateOnly OperationDate, int ExpectedRevision, string Reason);
public sealed record PendingPartyOpening(Guid Key, Guid PartyId, string PartyName, PartyOpeningRequest Payload)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
public sealed class PartyOpeningInput : IValidatableObject
{
    public string Side { get; set; } = "Customer";
    public string Direction { get; set; } = "1";
    [Required(ErrorMessage = "Devir tutarını girin."), Range(typeof(decimal), "0", "1000000000", ParseLimitsInInvariantCulture = true)] public decimal? Amount { get; set; }
    [Required(ErrorMessage = "Devir tarihi gereklidir.")] public DateOnly? OperationDate { get; set; }
    [Required(ErrorMessage = "Devir veya düzeltme nedenini açıklayın."), StringLength(500)] public string Reason { get; set; } = "";
    public PartyOpeningEntry? Previous { get; set; }
    public DateOnly Today { get; set; }
    public decimal? Balance => Amount * (Direction == "-1" ? -1 : 1);
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Amount is { } amount && decimal.Round(amount, 2) != amount) yield return new("Tutar en fazla iki ondalıklı olmalıdır.");
        if (Previous is null && Amount == 0) yield return new("İlk devir sıfır olamaz.");
        if (Previous is not null && Balance == Previous.Balance) yield return new("Mevcut devirden farklı bir tutar girin.");
        if (OperationDate is { } date && (date < new DateOnly(2000, 1, 1) || date > Today)) yield return new("Devir tarihi 2000 yılından önce veya gelecekte olamaz.");
    }
}
