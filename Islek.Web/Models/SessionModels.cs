namespace Islek.Web.Models;

public sealed record UserInfo(Guid UserId, string Email, string DisplayName);
public sealed record MembershipInfo(Guid TenantId, string Name, string Role, bool CanCollectPayments,
    bool CanSellOnCredit, bool CanReturnSales, bool CanRefundSales, bool CanChangeSalePrices, decimal MaxDiscountPercent)
{
    public bool IsOwner => Role == "Owner";
}

public sealed class LoginInput
{
    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "E-posta gereklidir.")]
    [System.ComponentModel.DataAnnotations.EmailAddress(ErrorMessage = "Geçerli bir e-posta girin.")]
    public string Email { get; set; } = "";
    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "Parola gereklidir.")]
    public string Password { get; set; } = "";
}
