using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
namespace Islek.Api.Security;

public sealed record SalesRequirement(string Operation) : IAuthorizationRequirement;
public sealed class SalesAccessHandler(VerifiedTenantContext tenant) : AuthorizationHandler<SalesRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, SalesRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && tenant.TenantId.HasValue &&
            (tenant.Role == MembershipRole.Owner || (tenant.Role == MembershipRole.Cashier && (requirement.Operation switch {
                "Read" => true, "Collect" => tenant.CanCollectPayments, "Return" => tenant.CanReturnSales, "Refund" => tenant.CanRefundSales,
                "Accounts" => tenant.CanCollectPayments || tenant.CanRefundSales, _ => false })))) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
public static class SalesVisibility
{
    public static IQueryable<Sale> Query(IslekDbContext db, VerifiedTenantContext tenant, IUserContext user) =>
        db.Sales.AsNoTracking().Where(x => tenant.Role == MembershipRole.Owner || x.CreatedByUserId == user.UserId);
}
