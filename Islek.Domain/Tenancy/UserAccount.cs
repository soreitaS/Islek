using Islek.Domain.Common;

namespace Islek.Domain.Tenancy;

/// <summary>İşletmeler arasında ortak kullanıcı kimliği. Giriş bilgisi içermez.</summary>
public sealed class UserAccount : Entity
{
    public string DisplayName { get; private set; } = null!;
    private UserAccount() { }

    public UserAccount(Guid id, string displayName)
    {
        Id = RequireId(id);
        DisplayName = RequireText(displayName, 200);
    }
}
