using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Islek.Infrastructure.Identity;

public sealed class IslekIdentityDbContextFactory : IDesignTimeDbContextFactory<IslekIdentityDbContext>
{
    public IslekIdentityDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Islek")
            ?? throw new InvalidOperationException("ConnectionStrings__Islek ortam değişkenini tanımlayın.");
        var options = new DbContextOptionsBuilder<IslekIdentityDbContext>();
        IslekIdentityDbContext.Configure(options, connection);
        return new IslekIdentityDbContext(options.Options);
    }
}
