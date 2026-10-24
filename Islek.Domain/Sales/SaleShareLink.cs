using Islek.Domain.Common;

namespace Islek.Domain.Sales;

public sealed class SaleShareLink : TenantEntity
{
    public Guid SaleId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string TokenHash { get; private set; } = null!;
    public string TokenCiphertext { get; private set; } = null!;
    public string SnapshotJson { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    private SaleShareLink() { }
    public SaleShareLink(Guid id, Guid tenantId, Guid saleId, Guid userId, string userName, DateTimeOffset expires,
        string hash, string ciphertext, string snapshot, string requestHash)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); SaleId = RequireId(saleId); CreatedByUserId = RequireId(userId);
        CreatedByName = RequireText(userName, 200); ExpiresAtUtc = expires.ToUniversalTime();
        TokenHash = RequireText(hash, 64); TokenCiphertext = RequireText(ciphertext, 4096);
        SnapshotJson = RequireText(snapshot, 2000000); RequestHash = RequireText(requestHash, 64);
    }
    public void Revoke(DateTimeOffset now) => RevokedAtUtc ??= now.ToUniversalTime();
}
