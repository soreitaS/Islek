using System.Text.Json.Serialization;

namespace Islek.Web.Models;

public sealed record CardImportRow(int Line, string[] Values, List<string> Errors);
public sealed record CardImportPreview(string[] Headers, List<CardImportRow> Rows, List<string> Errors, int ValidCount, string? Token, DateTimeOffset? ExpiresAtUtc);
public sealed record CardImportResult(Guid Id, string Kind, int RowCount, DateTimeOffset CreatedAtUtc, string CreatedByName, bool Replayed);
public sealed record PendingCardImport(Guid Key, string Kind, string Token, int RowCount, string FileName)
{
    [JsonIgnore] public string Raw { get; init; } = "";
}
