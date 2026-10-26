using Islek.Domain.Catalog;
using Islek.Domain.Common;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal static class EntityMapping
{
    public static void Common<TEntity>(EntityTypeBuilder<TEntity> builder) where TEntity : Entity
    {
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").HasDefaultValueSql("now()");
        builder.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc").HasDefaultValueSql("now()");
        builder.Property(x => x.Version).HasColumnName("xmin").IsRowVersion();
    }

    public static void TenantOwned<TEntity>(EntityTypeBuilder<TEntity> builder) where TEntity : TenantEntity
    {
        Common(builder);
        builder.Property(x => x.TenantId).HasColumnName("tenant_id");
        builder.HasKey(x => new { x.TenantId, x.Id });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants", t => t.HasCheckConstraint("ck_tenants_name", "btrim(name) <> ''"));
        EntityMapping.Common(builder);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> builder)
    {
        builder.ToTable("users", t => t.HasCheckConstraint("ck_users_display_name", "btrim(display_name) <> ''"));
        EntityMapping.Common(builder);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(200).IsRequired();
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<TenantMembership>
{
    public void Configure(EntityTypeBuilder<TenantMembership> builder)
    {
        builder.ToTable("memberships", t => t.HasCheckConstraint("ck_memberships_role", "role IN ('Owner', 'Employee', 'Cashier')"));
        EntityMapping.TenantOwned(builder);
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.CanCollectPayments).HasColumnName("can_collect_payments").HasDefaultValue(false);
        builder.Property(x => x.CanSellOnCredit).HasColumnName("can_sell_on_credit").HasDefaultValue(false);
        builder.Property(x => x.CanReturnSales).HasColumnName("can_return_sales").HasDefaultValue(false);
        builder.Property(x => x.CanRefundSales).HasColumnName("can_refund_sales").HasDefaultValue(false);
        builder.Property(x => x.CanChangeSalePrices).HasColumnName("can_change_sale_prices").HasDefaultValue(false);
        builder.Property(x => x.MaxDiscountPercent).HasColumnName("max_discount_percent").HasPrecision(5,2).HasDefaultValue(0m);
        builder.ToTable(t => t.HasCheckConstraint("ck_memberships_sales_access", "max_discount_percent BETWEEN 0 AND 100 AND (role <> 'Employee' OR (NOT can_collect_payments AND NOT can_sell_on_credit AND NOT can_return_sales AND NOT can_refund_sales AND NOT can_change_sale_prices AND max_discount_percent = 0)) AND (role <> 'Cashier' OR can_collect_payments OR can_sell_on_credit)"));
        builder.Property(x => x.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.IsActive).HasColumnName("is_active");
        builder.HasOne<UserAccount>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", t =>
        {
            t.HasCheckConstraint("ck_products_name", "btrim(name) <> ''");
            t.HasCheckConstraint("ck_products_sku", "btrim(sku) <> ''");
            t.HasCheckConstraint("ck_products_barcode", "barcode IS NULL OR btrim(barcode) <> ''");
            t.HasCheckConstraint("ck_products_unit", "btrim(unit) <> ''");
            t.HasCheckConstraint("ck_products_unit_price", "unit_price BETWEEN 0 AND 1000000000");
            t.HasCheckConstraint("ck_products_tax_rate", "tax_rate BETWEEN 0 AND 100");
            t.HasCheckConstraint("ck_products_kind", "kind IN ('Stock', 'Service')");
            t.HasCheckConstraint("ck_products_price_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')");
            t.HasCheckConstraint("ck_products_currency", "currency_code = 'TRY'");
            t.HasCheckConstraint("ck_products_minimum_stock", "minimum_stock_quantity IS NULL OR (kind = 'Stock' AND minimum_stock_quantity BETWEEN 0 AND 1000000)");
        });
        EntityMapping.TenantOwned(builder);
        builder.Property(x => x.Sku).HasColumnName("sku").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Category).HasColumnName("category").HasMaxLength(100);
        builder.Property(x => x.Brand).HasColumnName("brand").HasMaxLength(100);
        builder.Property(x => x.Barcode).HasColumnName("barcode").HasMaxLength(128);
        builder.Property(x => x.Unit).HasColumnName("unit").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(18, 4);
        builder.Property(x => x.TaxRate).HasColumnName("tax_rate").HasPrecision(5, 2);
        builder.Property(x => x.PriceMode).HasColumnName("price_mode").HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasMaxLength(3).IsRequired();
        builder.Property(x => x.IsActive).HasColumnName("is_active");
        builder.Property(x => x.MinimumStockQuantity).HasColumnName("minimum_stock_quantity").HasPrecision(18, 4);
        builder.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.Barcode }).IsUnique().HasFilter("barcode IS NOT NULL");
    }
}

internal sealed class PartyConfiguration : IEntityTypeConfiguration<Party>
{
    public void Configure(EntityTypeBuilder<Party> builder)
    {
        builder.ToTable("parties", t =>
        {
            t.HasCheckConstraint("ck_parties_name", "btrim(name) <> ''");
            t.HasCheckConstraint("ck_parties_code", "btrim(code) <> ''");
            t.HasCheckConstraint("ck_parties_general", "NOT is_general_customer OR (is_customer AND NOT is_supplier AND is_active AND phone IS NULL AND email IS NULL)");
            t.HasCheckConstraint("ck_parties_role", "is_customer OR is_supplier");
            t.HasCheckConstraint("ck_parties_phone", "phone IS NULL OR phone ~ '^[+][1-9][0-9]{7,14}$'");
        });
        EntityMapping.TenantOwned(builder);
        builder.Property(x => x.Code).HasColumnName("code").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(16);
        builder.Property(x => x.Email).HasColumnName("email").HasMaxLength(254);
        builder.Property(x => x.IsGeneralCustomer).HasColumnName("is_general_customer").HasDefaultValue(false);
        builder.HasIndex(x => x.TenantId).IsUnique().HasFilter("is_general_customer");
        builder.Property(x => x.IsCustomer).HasColumnName("is_customer");
        builder.Property(x => x.IsSupplier).HasColumnName("is_supplier");
        builder.Property(x => x.IsActive).HasColumnName("is_active");
        builder.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}
