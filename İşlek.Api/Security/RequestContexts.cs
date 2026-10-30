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

    public bool CanCollectPayments { get; private set; }
    public bool CanSellOnCredit { get; private set; }
    public bool CanReturnSales { get; private set; }
    public bool CanRefundSales { get; private set; }
    public bool CanChangeSalePrices { get; private set; }
    public decimal MaxDiscountPercent { get; private set; }

    internal void Initialize(Guid tenantId, MembershipRole role, bool collect = false, bool credit = false, bool returns = false, bool refunds = false, bool prices = false, decimal discount = 0)
    {
        if (TenantId.HasValue)
            throw new InvalidOperationException("İstek işletme bağlamı tekrar atanamaz.");
        TenantId = tenantId;
        Role = role; CanCollectPayments = collect; CanSellOnCredit = credit; CanReturnSales = returns; CanRefundSales = refunds; CanChangeSalePrices = prices; MaxDiscountPercent = discount;
    }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class TenantAccessAttribute : Attribute;
