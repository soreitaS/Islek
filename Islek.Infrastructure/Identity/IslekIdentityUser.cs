using Microsoft.AspNetCore.Identity;

namespace Islek.Infrastructure.Identity;

public sealed class IslekIdentityUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = "";
}
