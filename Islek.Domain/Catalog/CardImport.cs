using Islek.Domain.Common;
using Islek.Domain.Purchasing;

namespace Islek.Domain.Catalog;

public sealed class CardImport : PostedEntity
{
    public string Kind { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public int RowCount { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    private CardImport() { }
    public CardImport(Guid id, Guid tenantId, string kind, string hash, int count, Guid userId, string userName)
    {
        Id = RequireId(id); TenantId = RequireId(tenantId); Kind = RequireText(kind, 16);
        RequestHash = RequireText(hash, 64); RowCount = count; CreatedByUserId = RequireId(userId);
        CreatedByName = RequireText(userName, 200);
    }
}
