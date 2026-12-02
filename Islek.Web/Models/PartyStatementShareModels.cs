namespace Islek.Web.Models;

public sealed record PartyStatementShareInfo(Guid Id, DateOnly From, DateOnly To, DateTimeOffset ExpiresAtUtc, string Status);
public sealed record PartyStatementSharePage(int Offset, int Limit, bool HasMore, bool PublicBaseConfigured, List<PartyStatementShareInfo> Entries);
public sealed record PartyStatementShareResult(PartyStatementShareInfo Link, string? Path, string? Url);
