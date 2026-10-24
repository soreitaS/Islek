using Islek.Domain.Tenancy;

namespace Islek.Infrastructure.Persistence;

/// <summary>Kimlik/üyelik doğrulaması kurulana kadar erişim kapalıdır; header/body okunmaz.</summary>
public sealed class UnresolvedTenantContext : ITenantContext
{
    public Guid? TenantId => null;
}
