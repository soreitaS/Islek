using Islek.Domain.Common;

namespace Islek.Domain.Parties;

public sealed class PartyStatementShareLink : TenantEntity
{
    public Guid PartyId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public DateOnly From { get; private set; }
    public DateOnly To { get; private set; }
    public int ValidForDays { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string TokenHash { get; private set; } = null!;

    private PartyStatementShareLink() { }

    public PartyStatementShareLink(Guid id, Guid tenantId, Guid partyId, Guid userId, DateOnly from, DateOnly to,
        int days, DateTimeOffset issuedAt, string tokenHash)
    {
        Id = RequireId(id);
        TenantId = RequireId(tenantId);
        PartyId = RequireId(partyId);
        CreatedByUserId = RequireId(userId);
        if (from > to || days is not (1 or 7 or 30))
            throw new ArgumentException("Geçerli bir dönem ve bağlantı süresi seçin.");
        From = from;
        To = to;
        ValidForDays = days;
        ExpiresAtUtc = issuedAt.ToUniversalTime().AddDays(days);
        TokenHash = RequireText(tokenHash, 64);
    }
}
