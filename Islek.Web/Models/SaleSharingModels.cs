using System.Text.Json;
using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record SaleDueDateCommand([property: JsonRequired] DateOnly? DueDate, [property: JsonRequired] int ExpectedRevision, string Reason);
public sealed record DueDateEntry(Guid Id, int Revision, DateOnly? PreviousDueDate, DateOnly? DueDate, string Reason, string CreatedByName, DateTimeOffset CreatedAtUtc);
public sealed record SaleDueDateState(Guid SaleId, string Number, DateOnly OperationDate, DateOnly? InitialDueDate, DateOnly? DueDate, int Revision, List<DueDateEntry> Entries);
public sealed record ShareDuration([property: JsonRequired] int Days);
public sealed record SaleShareLink(Guid Id, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, DateTimeOffset? RevokedAtUtc,
    string CreatedByName, string Status, string? Path, string? Url);
public sealed record SaleSharePage(int TotalCount, int Offset, int Limit, bool HasMore, bool PublicBaseConfigured, List<SaleShareLink> Entries);
public sealed record SaleShareResult(bool PublicBaseConfigured, SaleShareLink Link);
public sealed record SaleReminder(Guid SaleId, string Number, string CustomerName, decimal RemainingAmount, DateOnly? DueDate,
    DateTimeOffset PreparedAtUtc, string Message, string? Phone);
public sealed record SaleReminderResult(SaleReminder Reminder, bool PublicBaseConfigured, SaleShareLink? Link);
public sealed record PreparedSaleFile(string Url, string Filename, bool CanShare);
public sealed record PendingSaleCommunication(Guid Key, Guid SaleId, JsonElement Payload, string? SaleNumber = null)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
