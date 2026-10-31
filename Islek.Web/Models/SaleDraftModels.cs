using System.Text.Json;

namespace Islek.Web.Models;

public sealed record SaleDraftDocument(Guid Id, int Revision, string Title, string Status, JsonElement Content, string? UpdatedAt);
public sealed record SaleDraftReview(List<string> Errors, List<string> Changes);
public sealed record SaleDraftChoice(SaleDraftDocument Draft, bool Restored);
public sealed record SaleDraftState(string Message, bool Blocked);
