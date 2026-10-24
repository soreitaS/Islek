using Islek.Domain.Catalog;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace Islek.Tests.Persistence;

public sealed class PostgresPersistenceTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Tenant_filters_and_RLS_isolate_every_table_even_when_EF_filters_are_disabled()
    {
        var a = await fixture.SeedTenantAsync();
        await fixture.SeedTenantAsync();
        await using var privileged = fixture.Context(a.TenantId, admin: true);
        Assert.Equal(a.ProductId, (await privileged.Products.SingleAsync()).Id);
        Assert.Equal(a.TenantId, (await privileged.Tenants.SingleAsync()).Id);
        Assert.Equal(a.TenantId, (await privileged.Memberships.SingleAsync()).TenantId);
        Assert.Equal(a.TenantId, (await privileged.Parties.SingleAsync()).TenantId);
        Assert.Equal(a.UserId, (await privileged.Users.SingleAsync()).Id);
        await using var db = fixture.Context(a.TenantId);
        Assert.Equal(a.ProductId, (await db.Products.SingleAsync()).Id);
        Assert.Equal(a.ProductId, (await db.Products.IgnoreQueryFilters().SingleAsync()).Id);
        Assert.Equal(a.TenantId, (await db.Tenants.IgnoreQueryFilters().SingleAsync()).Id);
        Assert.Equal(a.TenantId, (await db.Memberships.IgnoreQueryFilters().SingleAsync()).TenantId);
        Assert.Equal(a.TenantId, (await db.Parties.IgnoreQueryFilters().SingleAsync()).TenantId);
        Assert.Equal(a.UserId, (await db.Users.IgnoreQueryFilters().SingleAsync()).Id);
        Assert.Equal(a.UserId, (await db.Users.SingleAsync()).Id);
    }

    [PostgresFact]
    public async Task Missing_tenant_returns_no_rows_even_with_disabled_filters()
    {
        await fixture.SeedTenantAsync();
        await using var db = fixture.Context(null);
        Assert.Empty(await db.Products.ToListAsync());
        Assert.Empty(await db.Products.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.Tenants.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.Memberships.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.Parties.IgnoreQueryFilters().ToListAsync());
        Assert.Empty(await db.Users.IgnoreQueryFilters().ToListAsync());
    }

    [PostgresFact]
    public async Task RLS_blocks_cross_tenant_raw_insert_update_and_delete()
    {
        var a = await fixture.SeedTenantAsync();
        var b = await fixture.SeedTenantAsync();
        await using var db = fixture.Context(a.TenantId);
        Assert.Equal(0, await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE islek.products SET name = 'Sızma' WHERE tenant_id = {b.TenantId}"));
        Assert.Equal(0, await db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM islek.products WHERE tenant_id = {b.TenantId}"));
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO islek.parties (tenant_id, id, code, name, is_customer, is_supplier, is_active)
            VALUES ({b.TenantId}, {Guid.NewGuid()}, 'INTRUSION', 'Sızma', true, false, true)
            """));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        await using var verify = fixture.Context(b.TenantId);
        Assert.Equal("Telefon kılıfı", (await verify.Products.SingleAsync()).Name);
    }

    [PostgresFact]
    public async Task Reused_pooled_connection_cannot_retain_previous_tenant()
    {
        var a = await fixture.SeedTenantAsync();
        var b = await fixture.SeedTenantAsync();
        foreach (var tenant in new Guid?[] { a.TenantId, b.TenantId, null, a.TenantId, null, b.TenantId })
        {
            await using var db = fixture.Context(tenant);
            var products = await db.Products.IgnoreQueryFilters().AsNoTracking().ToListAsync();
            if (tenant.HasValue)
            {
                Assert.Equal(tenant.Value, Assert.Single(products).TenantId);
                Assert.Equal(tenant.Value, db.Products.IgnoreQueryFilters().Single().TenantId);
            }
            else
                Assert.Empty(products);
        }
    }

    [PostgresFact]
    public async Task Barcode_and_sku_are_unique_within_tenant_and_allow_multiple_missing_barcodes()
    {
        var a = await fixture.SeedTenantAsync();
        await fixture.SeedTenantAsync(); // Aynı SKU ve barkod başka işletmede geçerli.
        await using (var db = fixture.Context(a.TenantId))
        {
            db.Products.AddRange(
                new Product(Guid.NewGuid(), a.TenantId, "NO-BARCODE-1", "Birinci ürün"),
                new Product(Guid.NewGuid(), a.TenantId, "NO-BARCODE-2", "İkinci ürün", "  "));
            await db.SaveChangesAsync();
        }
        foreach (var (sku, barcode) in new[] { ("DIFFERENT-SKU", "8680000000001"), ("KILIF-01", "DIFFERENT-BARCODE") })
        {
            await using var db = fixture.Context(a.TenantId);
            db.Products.Add(new Product(Guid.NewGuid(), a.TenantId, sku, "Mükerrer", barcode));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }
    }

    [PostgresFact]
    public async Task Stale_update_is_rejected_by_xmin_and_audit_times_are_UTC()
    {
        var a = await fixture.SeedTenantAsync();
        await using var first = fixture.Context(a.TenantId);
        await using var second = fixture.Context(a.TenantId);
        var product1 = await first.Products.SingleAsync();
        var product2 = await second.Products.SingleAsync();
        var originalVersion = product1.Version;
        var created = product1.CreatedAtUtc;
        product1.Rename("Yeni ürün adı");
        await first.SaveChangesAsync();
        Assert.NotEqual(originalVersion, product1.Version);
        Assert.Equal(created, product1.CreatedAtUtc);
        Assert.True(product1.UpdatedAtUtc >= created);
        Assert.Equal(TimeSpan.Zero, product1.UpdatedAtUtc.Offset);
        product2.Rename("Eski ekrandan değişiklik");
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Forged_detached_entity_cannot_update_foreign_tenant_by_known_id()
    {
        var a = await fixture.SeedTenantAsync();
        var b = await fixture.SeedTenantAsync();
        await using var db = fixture.Context(a.TenantId);
        var forged = new Product(b.ProductId, a.TenantId, "KILIF-01", "Sızma");
        db.Products.Update(forged);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        await using var verify = fixture.Context(b.TenantId);
        Assert.Equal("Telefon kılıfı", (await verify.Products.SingleAsync()).Name);
    }

    [PostgresFact]
    public async Task Failed_save_rolls_back_all_new_rows()
    {
        var a = await fixture.SeedTenantAsync();
        var newId = Guid.NewGuid();
        await using (var db = fixture.Context(a.TenantId))
        {
            db.Products.AddRange(new Product(newId, a.TenantId, "NEW", "Yeni ürün"),
                new Product(Guid.NewGuid(), a.TenantId, "KILIF-01", "Mükerrer SKU"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        await using var verify = fixture.Context(a.TenantId);
        Assert.False(await verify.Products.AnyAsync(x => x.Id == newId));
    }

    [PostgresFact]
    public async Task Database_constraints_reject_invalid_tax_and_missing_user_reference()
    {
        var a = await fixture.SeedTenantAsync();
        await using var db = fixture.Context(a.TenantId);
        var check = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE islek.products SET tax_rate = 101 WHERE id = {a.ProductId}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, check.SqlState);
        db.Memberships.Add(new TenantMembership(Guid.NewGuid(), a.TenantId, Guid.NewGuid(), MembershipRole.Employee));
        var foreignKey = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(foreignKey.InnerException).SqlState);
    }

    [PostgresFact]
    public async Task Migrations_can_be_rolled_back_and_reapplied_without_model_drift()
    {
        await using var db = fixture.Context(null, admin: true);
        Assert.False(db.Database.HasPendingModelChanges());
        await db.GetService<IMigrator>().MigrateAsync("0");
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
        await fixture.MigrateAndGrantAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        // Yeniden kurulumda RLS politikaları da geri gelmiş olmalı.
        await fixture.SeedTenantAsync();
        await using var anonymous = fixture.Context(null);
        Assert.Empty(await anonymous.Products.IgnoreQueryFilters().ToListAsync());
    }
}
