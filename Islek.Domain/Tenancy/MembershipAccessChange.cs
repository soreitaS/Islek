using System.Text.Json;
using Islek.Domain.Purchasing;
namespace Islek.Domain.Tenancy;

public sealed class MembershipAccessChange : PostedEntity
{
    public Guid MembershipId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public string BeforeJson { get; private set; } = null!;
    public string AfterJson { get; private set; } = null!;
    private MembershipAccessChange() { }
    public static string Snapshot(TenantMembership m) => JsonSerializer.Serialize(new { m.Role, m.IsActive, m.CanCollectPayments, m.CanSellOnCredit, m.CanReturnSales, m.CanRefundSales, m.CanChangeSalePrices, MaxDiscountPercent = decimal.Parse(m.MaxDiscountPercent.ToString("G29", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture) });
    public MembershipAccessChange(TenantMembership m, Guid userId, string userName, string reason, string before)
    {
        Id = Guid.NewGuid(); TenantId = m.TenantId; MembershipId = m.Id; CreatedByUserId = RequireId(userId);
        CreatedByName = RequireText(userName, 200); Reason = RequireText(reason, 500); BeforeJson = before; AfterJson = Snapshot(m);
    }
}
