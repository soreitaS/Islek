using Islek.Domain.Common;

namespace Islek.Domain.Tenancy;

public enum MembershipRole { Owner, Employee, Cashier }

public sealed class TenantMembership : TenantEntity
{
    public Guid UserId { get; private set; }
    public MembershipRole Role { get; private set; }
    public bool CanCollectPayments { get; private set; }
    public bool CanSellOnCredit { get; private set; }
    public bool CanReturnSales { get; private set; }
    public bool CanRefundSales { get; private set; }
    public bool CanChangeSalePrices { get; private set; }
    public decimal MaxDiscountPercent { get; private set; }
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
        CanCollectPayments = role == MembershipRole.Cashier;
    }

    public void Deactivate()
    {
        if (Role == MembershipRole.Owner)
            throw new InvalidOperationException("İşletme sahibi bu akıştan çıkarılamaz.");
        IsActive = false;
        ClearSalesAccess();
    }

    public void Reactivate() { if (Role != MembershipRole.Owner) ClearSalesAccess(); IsActive = true; }
    private void ClearSalesAccess()
    {
        Role = MembershipRole.Employee;
        CanCollectPayments = CanSellOnCredit = CanReturnSales = CanRefundSales = CanChangeSalePrices = false;
        MaxDiscountPercent = 0;
    }
    public void ConfigureSalesAccess(MembershipRole role, bool collect, bool credit, bool returns, bool refunds, bool prices, decimal discount)
    {
        if (Role == MembershipRole.Owner || role == MembershipRole.Owner) throw new ArgumentException("İşletme sahibi rolü bu akışta değiştirilemez veya verilemez.");
        if (!IsActive) throw new ArgumentException("Önce çalışanın işletme erişimini etkinleştirin.");
        if (role is not (MembershipRole.Employee or MembershipRole.Cashier) || discount is < 0 or > 100 || decimal.Round(discount, 2) != discount)
            throw new ArgumentException("Rol veya iskonto sınırı geçersiz.");
        if (role == MembershipRole.Employee && (collect || credit || returns || refunds || prices || discount != 0))
            throw new ArgumentException("Salt okunur çalışana satış izni verilemez.");
        if (role == MembershipRole.Cashier && !collect && !credit) throw new ArgumentException("Kasiyere peşin tahsilat veya veresiye satış izni verin.");
        Role = role; CanCollectPayments = collect; CanSellOnCredit = credit; CanReturnSales = returns;
        CanRefundSales = refunds; CanChangeSalePrices = prices; MaxDiscountPercent = discount;
    }
}
