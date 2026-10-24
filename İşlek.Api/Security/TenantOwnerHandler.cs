using Islek.Domain.Tenancy;
using Microsoft.AspNetCore.Authorization;

namespace Islek.Api.Security;

public sealed class TenantOwnerRequirement : IAuthorizationRequirement;

public sealed class TenantOwnerHandler(VerifiedTenantContext tenant) : AuthorizationHandler<TenantOwnerRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, TenantOwnerRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && tenant.TenantId.HasValue && tenant.Role == MembershipRole.Owner)
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
