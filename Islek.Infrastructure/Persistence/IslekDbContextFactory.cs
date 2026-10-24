using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Islek.Infrastructure.Persistence;

public sealed class IslekDbContextFactory : IDesignTimeDbContextFactory<IslekDbContext>
{
    public IslekDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Islek")
            ?? throw new InvalidOperationException("Migration için ConnectionStrings__Islek ortam değişkenini tanımlayın.");
        var options = new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(connectionString).Options;
        return new IslekDbContext(options, new UnresolvedTenantContext());
    }
}
