using Islek.Domain.Catalog;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Persistence;

public sealed class TenantWriteGuardTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Missing_or_foreign_tenant_is_rejected_before_opening_connection(bool missing, bool async)
    {
        var tenantId = Guid.NewGuid();
        var options = new DbContextOptionsBuilder<IslekDbContext>()
            .UseNpgsql("Host=localhost;Database=never_opened;Username=none").Options;
        await using var db = new IslekDbContext(options, new TestTenantContext(missing ? null : Guid.NewGuid()));
        db.Products.Add(new Product(Guid.NewGuid(), tenantId, "SKU", "Ürün"));
        if (async)
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        else
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }
}
