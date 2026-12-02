using Islek.Domain.Common;

namespace Islek.Domain.Parties;

public sealed class PartyStatementShareAccessLog : TenantEntity
{
    public Guid ShareLinkId { get; private set; }
    public DateTimeOffset AccessedAtUtc { get; private set; }
    public string Outcome { get; private set; } = null!;
    public string? ClientIp { get; private set; }

    private PartyStatementShareAccessLog() { }

    public PartyStatementShareAccessLog(Guid id, Guid tenantId, Guid shareLinkId, DateTimeOffset accessedAtUtc,
        string outcome, string? clientIp)
    {
        Id = RequireId(id);
        TenantId = RequireId(tenantId);
        ShareLinkId = RequireId(shareLinkId);
        if (outcome is not ("Granted" or "Expired" or "Revoked" or "Rejected"))
            throw new ArgumentException("Geçerli bir erişim sonucu gereklidir.", nameof(outcome));
        AccessedAtUtc = accessedAtUtc.ToUniversalTime();
        Outcome = outcome;
        ClientIp = NormalizeIp(clientIp);
    }

    private static string? NormalizeIp(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= 64 ? trimmed : trimmed[..64];
    }
}
