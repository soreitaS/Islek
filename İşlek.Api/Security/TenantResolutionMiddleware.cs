using Islek.Infrastructure.Identity;

namespace Islek.Api.Security;

public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, VerifiedTenantContext tenant)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<TenantAccessAttribute>() is not null &&
            context.User.Identity?.IsAuthenticated == true)
        {
            if (!Guid.TryParse(context.Request.RouteValues["tenantId"]?.ToString(), out var tenantId) || tenantId == Guid.Empty)
            {
                await Results.Problem(statusCode: 400, title: "Geçerli işletme kimliği gereklidir.").ExecuteAsync(context);
                return;
            }
            var memberships = context.RequestServices.GetRequiredService<MembershipDirectory>();
            var membership = await memberships.FindActiveAsync(tenantId, context.RequestAborted);
            if (membership is null)
            {
                await Results.Problem(statusCode: 403, title: "Bu işletmeye erişim yetkiniz yok.").ExecuteAsync(context);
                return;
            }
            tenant.Initialize(membership.TenantId, membership.Role, membership.CanCollectPayments, membership.CanSellOnCredit, membership.CanReturnSales, membership.CanRefundSales, membership.CanChangeSalePrices, membership.MaxDiscountPercent);
        }
        await next(context);
    }
}
