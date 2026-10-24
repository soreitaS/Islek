using System.Security.Claims;
using Islek.Domain.Tenancy;

namespace Islek.Api.Security;

public sealed class RequestUserContext(IHttpContextAccessor accessor) : IUserContext
{
    public Guid? UserId => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user &&
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id != Guid.Empty ? id : null;
}

public sealed class VerifiedTenantContext : ITenantContext
{
    public Guid? TenantId { get; private set; }
    public MembershipRole? Role { get; private set; }

    internal void Initialize(Guid tenantId, MembershipRole role)
    {
        if (TenantId.HasValue)
            throw new InvalidOperationException("İstek işletme bağlamı tekrar atanamaz.");
        TenantId = tenantId;
        Role = role;
    }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class TenantAccessAttribute : Attribute;
