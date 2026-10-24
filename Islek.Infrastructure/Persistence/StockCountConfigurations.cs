using Islek.Domain.Catalog;
using Islek.Domain.Inventory;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class StockCountConfiguration : IEntityTypeConfiguration<StockCount>
{
    public void Configure(EntityTypeBuilder<StockCount> b)
    {
        PurchasingMapping.Map(b, "stock_counts");
        b.Property(x => x.Sku).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Unit).HasMaxLength(20);
        b.Property(x => x.CreatedByName).HasMaxLength(200); b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.Property(x => x.SystemQuantity).HasPrecision(18, 4); b.Property(x => x.CountedQuantity).HasPrecision(18, 4);
        b.Property(x => x.Difference).HasPrecision(18, 4); b.Property(x => x.UnitCost).HasPrecision(24, 8);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ProductId });
        b.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_count_quantity", "system_quantity >= 0 AND counted_quantity BETWEEN 0 AND 1000000 AND difference = counted_quantity - system_quantity AND stock_revision >= 0");
            t.HasCheckConstraint("ck_count_cost", "unit_cost >= 0 AND ((difference > 0 AND net_cost >= 0) OR (difference < 0 AND net_cost <= 0) OR (difference = 0 AND net_cost = 0))");
            t.HasCheckConstraint("ck_count_reason", "btrim(reason) <> ''");
            t.HasCheckConstraint("ck_count_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0"); });
    }
}
internal sealed class StockCountOutboxConfiguration : IEntityTypeConfiguration<StockCountOutboxEvent>
{
    public void Configure(EntityTypeBuilder<StockCountOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "stock_count_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.CountId }).IsUnique();
        b.HasOne<StockCount>().WithMany().HasForeignKey(x => new { x.TenantId, x.CountId }).OnDelete(DeleteBehavior.Restrict);
    }
}
