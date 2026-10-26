using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> b)
    {
        PurchasingMapping.Map(b, "sales");
        b.Property(x => x.PaidAtCheckout).HasDefaultValue(false);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.Property(x => x.CustomerName).HasMaxLength(200); b.Property(x => x.CustomerCode).HasMaxLength(64);
        b.Property(x => x.Reference).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.DueDate, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.CustomerId });
        b.HasOne<Party>().WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.TenantId, x.SaleId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => { t.HasCheckConstraint("ck_sale_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount");
            t.HasCheckConstraint("ck_sale_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
            t.HasCheckConstraint("ck_sale_checkout", "NOT paid_at_checkout OR due_date IS NULL");
            t.HasCheckConstraint("ck_sale_due_date", "due_date IS NULL OR (due_date >= operation_date AND due_date <= DATE '2100-12-31')"); });
    }
}
internal sealed class SaleLineConfiguration : IEntityTypeConfiguration<SaleLine>
{
    public void Configure(EntityTypeBuilder<SaleLine> b)
    {
        PurchasingMapping.Map(b, "sale_lines");
        b.Property(x => x.DiscountKind).HasConversion<string>().HasMaxLength(20).HasDefaultValue(DiscountKind.None);
        b.Property(x => x.DiscountValue).HasDefaultValue(0m);
        b.Property(x => x.DiscountAmount).HasDefaultValue(0m);
        b.Property(x => x.DiscountNetAmount).HasDefaultValue(0m);
        b.Property(x => x.DiscountReason).HasMaxLength(500);
        b.ToTable(t => t.HasCheckConstraint("ck_sale_lines_discount", "discount_amount >= 0 AND discount_net_amount >= 0 AND ((discount_kind = 'None' AND discount_value = 0 AND discount_amount = 0 AND discount_net_amount = 0 AND discount_reason IS NULL) OR (discount_kind IN ('Amount','Percentage') AND discount_value > 0 AND (discount_kind <> 'Percentage' OR discount_value <= 100) AND discount_reason IS NOT NULL AND btrim(discount_reason) <> ''))"));
        b.Property(x => x.Sku).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Unit).HasMaxLength(20);
        b.Property(x => x.Quantity).HasPrecision(18, 4); b.Property(x => x.UnitPrice).HasPrecision(18, 4);
        b.Property(x => x.UnitCost).HasPrecision(24, 8); b.Property(x => x.TaxRate).HasPrecision(5, 2);
        b.Property(x => x.PriceMode).HasConversion<string>().HasMaxLength(20); b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.SaleId, x.Position }).IsUnique();
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ProductId });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.SaleId, x.ProductId });
        b.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_sale_line_values", "quantity > 0 AND quantity <= 1000000 AND unit_price BETWEEN 0 AND 1000000000 AND tax_rate BETWEEN 0 AND 100 AND position > 0");
            t.HasCheckConstraint("ck_sale_line_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount AND unit_cost >= 0 AND net_cost >= 0");
            t.HasCheckConstraint("ck_sale_line_kind", "kind = 'Stock' OR (kind = 'Service' AND unit_cost = 0 AND net_cost = 0)");
            t.HasCheckConstraint("ck_sale_line_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')"); });
    }
}
internal sealed class SaleOutboxConfiguration : IEntityTypeConfiguration<SaleOutboxEvent>
{
    public void Configure(EntityTypeBuilder<SaleOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "sale_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.SaleId }).IsUnique();
        b.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.SaleId }).OnDelete(DeleteBehavior.Restrict);
    }
}
