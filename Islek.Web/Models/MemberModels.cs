using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Islek.Web.Models;

public sealed record MemberInfo(Guid Id, Guid UserId, string DisplayName, string Role, bool IsActive, uint Version,
    bool CanCollectPayments, bool CanSellOnCredit, bool CanReturnSales, bool CanRefundSales, bool CanChangeSalePrices, decimal MaxDiscountPercent);
public sealed record MemberAccessHistory(DateTimeOffset CreatedAtUtc, string CreatedByName, string Reason, JsonElement Before, JsonElement After);
public sealed record MemberPermissionsBody(string Role, bool CanCollectPayments, bool CanSellOnCredit, bool CanReturnSales,
    bool CanRefundSales, bool CanChangeSalePrices, decimal MaxDiscountPercent, uint Version, string Reason);
public sealed class MemberAddInput : IValidatableObject
{
    public string UserCode { get; set; } = "";
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!Guid.TryParseExact(UserCode.Trim(), "D", out var id) || id == Guid.Empty) yield return new("Geçerli kullanıcı kodunu UUID biçiminde girin.");
    }
    public Guid UserId => Guid.Parse(UserCode.Trim());
}
public sealed class MemberPermissionsInput : IValidatableObject
{
    public string Role { get; set; } = "Employee";
    public bool CanCollectPayments { get; set; }
    public bool CanSellOnCredit { get; set; }
    public bool CanReturnSales { get; set; }
    public bool CanRefundSales { get; set; }
    public bool CanChangeSalePrices { get; set; }
    public decimal? MaxDiscountPercent { get; set; } = 0;
    [Required(ErrorMessage = "Yetki değişikliği nedenini girin."), StringLength(500, ErrorMessage = "Neden en fazla 500 karakter olabilir.")]
    public string Reason { get; set; } = "";
    public void ClearPermissions() { CanCollectPayments = CanSellOnCredit = CanReturnSales = CanRefundSales = CanChangeSalePrices = false; MaxDiscountPercent = 0; }
    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Role is not ("Employee" or "Cashier")) yield return new("Çalışan veya kasiyer rolü seçin.");
        if (MaxDiscountPercent is not (>= 0 and <= 100) || decimal.Round(MaxDiscountPercent ?? 0, 2) != MaxDiscountPercent)
            yield return new("İskonto sınırı %0–100 arasında ve en fazla iki ondalıklı olmalıdır.");
        if (Role == "Employee" && (CanCollectPayments || CanSellOnCredit || CanReturnSales || CanRefundSales || CanChangeSalePrices || MaxDiscountPercent != 0))
            yield return new("Salt okunur çalışana satış izni verilemez.");
        if (Role == "Cashier" && !CanCollectPayments && !CanSellOnCredit) yield return new("Kasiyere peşin tahsilat veya veresiye satış izni verin.");
    }
    public MemberPermissionsBody ToRequest(uint version) => new(Role, CanCollectPayments, CanSellOnCredit, CanReturnSales,
        CanRefundSales, CanChangeSalePrices, MaxDiscountPercent!.Value, version, Reason.Trim());
    public static MemberPermissionsInput From(MemberInfo m) => new() { Role = m.Role, CanCollectPayments = m.CanCollectPayments,
        CanSellOnCredit = m.CanSellOnCredit, CanReturnSales = m.CanReturnSales, CanRefundSales = m.CanRefundSales,
        CanChangeSalePrices = m.CanChangeSalePrices, MaxDiscountPercent = m.MaxDiscountPercent };
}
