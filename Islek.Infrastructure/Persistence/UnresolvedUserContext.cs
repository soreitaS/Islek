using Islek.Domain.Tenancy;

namespace Islek.Infrastructure.Persistence;

public sealed class UnresolvedUserContext : IUserContext
{
    public Guid? UserId => null;
}
