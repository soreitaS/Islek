using Islek.Domain.Purchasing;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class PurchaseReturnConfiguration : IEntityTypeConfiguration<PurchaseReturn>
{
    public void Configure(EntityTypeBuilder<PurchaseReturn> b)
    {
        PurchasingMapping.Map(b, "purchase_returns");
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.ReceiptNumber).HasMaxLength(40);
        b.Property(x => x.SupplierName).HasMaxLength(200); b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.Property(x => x.RequestHash).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.SupplierId });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ReceiptId });
        b.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptId, x.SupplierId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.TenantId, x.ReturnId, x.ReceiptId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ReceiptId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_purchase_return_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount AND net_cost >= 0");
            t.HasCheckConstraint("ck_purchase_return_reason", "btrim(reason) <> ''");
            t.HasCheckConstraint("ck_purchase_return_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0"); });
    }
}
internal sealed class PurchaseReturnLineConfiguration : IEntityTypeConfiguration<PurchaseReturnLine>
{
    public void Configure(EntityTypeBuilder<PurchaseReturnLine> b)
    {
        PurchasingMapping.Map(b, "purchase_return_lines");
        b.Property(x => x.Sku).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Unit).HasMaxLength(20);
        b.Property(x => x.Quantity).HasPrecision(18, 4); b.Property(x => x.UnitPrice).HasPrecision(18, 4);
        b.Property(x => x.TaxRate).HasPrecision(5, 2);
        b.Property(x => x.PriceMode).HasConversion<string>().HasMaxLength(20);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ProductId });
        b.HasIndex(x => new { x.TenantId, x.ReturnId, x.ReceiptLineId }).IsUnique();
        b.HasOne<GoodsReceiptLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptLineId, x.ReceiptId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ReceiptId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_purchase_return_line_values", "quantity > 0 AND quantity <= 1000000 AND net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount AND net_cost >= 0");
            t.HasCheckConstraint("ck_purchase_return_line_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')"); });
    }
}
internal sealed class PurchaseReturnOutboxConfiguration : IEntityTypeConfiguration<PurchaseReturnOutboxEvent>
{
    public void Configure(EntityTypeBuilder<PurchaseReturnOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "purchase_return_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.ReturnId }).IsUnique();
        b.HasOne<PurchaseReturn>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReturnId }).OnDelete(DeleteBehavior.Restrict);
    }
}
