using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Identity;

public sealed record MembershipSummary(Guid TenantId, string Name, MembershipRole Role, bool CanCollectPayments = false, bool CanSellOnCredit = false, bool CanReturnSales = false, bool CanRefundSales = false, bool CanChangeSalePrices = false, decimal MaxDiscountPercent = 0);

/// <summary>İşletme seçilmeden önce yalnızca oturum sahibinin üyeliklerini okur.</summary>
public sealed class MembershipDirectory(DbContextOptions<IslekDbContext> options, IUserContext userContext)
{
    public async Task<MembershipSummary?> FindActiveAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (userContext.UserId is not { } userId)
            return null;
        await using var db = new IslekDbContext(options, new UnresolvedTenantContext(), userContext);
        return await (from membership in db.Memberships.IgnoreQueryFilters().AsNoTracking()
                      join tenant in db.Tenants.IgnoreQueryFilters() on membership.TenantId equals tenant.Id
                      where membership.UserId == userId && membership.TenantId == tenantId && membership.IsActive
                      select new MembershipSummary(tenant.Id, tenant.Name, membership.Role, membership.CanCollectPayments, membership.CanSellOnCredit, membership.CanReturnSales, membership.CanRefundSales, membership.CanChangeSalePrices, membership.MaxDiscountPercent))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<List<MembershipSummary>> ListActiveAsync(CancellationToken cancellationToken)
    {
        if (userContext.UserId is not { } userId)
            throw new InvalidOperationException("Giriş gereklidir.");
        await using var db = new IslekDbContext(options, new UnresolvedTenantContext(), userContext);
        return await (from membership in db.Memberships.IgnoreQueryFilters().AsNoTracking()
                      join tenant in db.Tenants.IgnoreQueryFilters() on membership.TenantId equals tenant.Id
                      where membership.UserId == userId && membership.IsActive
                      orderby tenant.Name
                      select new MembershipSummary(tenant.Id, tenant.Name, membership.Role, membership.CanCollectPayments, membership.CanSellOnCredit, membership.CanReturnSales, membership.CanRefundSales, membership.CanChangeSalePrices, membership.MaxDiscountPercent)).ToListAsync(cancellationToken);
    }

    public async Task<MembershipSummary> CreateTenantAsync(string name, CancellationToken cancellationToken)
    {
        var userId = userContext.UserId ?? throw new InvalidOperationException("Giriş gereklidir.");
        var tenantId = Guid.NewGuid();
        await using var db = new IslekDbContext(options, new NewTenantContext(tenantId), userContext);
        var tenant = new Tenant(tenantId, name);
        db.Tenants.Add(tenant);
        db.Memberships.Add(new TenantMembership(Guid.NewGuid(), tenantId, userId, MembershipRole.Owner));
        await db.SaveChangesAsync(cancellationToken);
        return new MembershipSummary(tenantId, tenant.Name, MembershipRole.Owner);
    }

    private sealed record NewTenantContext(Guid? TenantId) : ITenantContext;
}
