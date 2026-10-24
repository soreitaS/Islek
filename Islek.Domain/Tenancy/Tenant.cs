using Islek.Domain.Common;

namespace Islek.Domain.Tenancy;

public sealed class Tenant : Entity
{
    public string Name { get; private set; } = null!;
    private Tenant() { }

    public Tenant(Guid id, string name)
    {
        Id = RequireId(id);
        Rename(name);
    }

    public void Rename(string name) => Name = RequireText(name, 200);
}
