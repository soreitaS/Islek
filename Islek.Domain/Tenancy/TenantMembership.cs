using Islek.Domain.Common;

namespace Islek.Domain.Tenancy;

public enum MembershipRole { Owner, Employee }

public sealed class TenantMembership : TenantEntity
{
    public Guid UserId { get; private set; }
    public MembershipRole Role { get; private set; }
    public bool IsActive { get; private set; } = true;
    private TenantMembership() { }

    public TenantMembership(Guid id, Guid tenantId, Guid userId, MembershipRole role)
    {
        if (!Enum.IsDefined(role))
            throw new ArgumentOutOfRangeException(nameof(role));
        Id = RequireId(id);
        TenantId = RequireId(tenantId);
        UserId = RequireId(userId);
        Role = role;
    }

    public void Deactivate()
    {
        if (Role == MembershipRole.Owner)
            throw new InvalidOperationException("İşletme sahibi bu akıştan çıkarılamaz.");
        IsActive = false;
    }

    public void Reactivate() => IsActive = true;
}
