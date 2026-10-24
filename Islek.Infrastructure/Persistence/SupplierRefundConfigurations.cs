using Islek.Domain.Finance;
using Islek.Domain.Purchasing;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class SupplierRefundConfiguration : IEntityTypeConfiguration<SupplierRefund>
{
    public void Configure(EntityTypeBuilder<SupplierRefund> b)
    {
        PurchasingMapping.Map(b, "supplier_refunds");
        b.Property(x => x.AccountCode).HasMaxLength(64); b.Property(x => x.AccountName).HasMaxLength(200);
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.ReceiptNumber).HasMaxLength(40);
        b.Property(x => x.SupplierName).HasMaxLength(200); b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.RequestHash).HasMaxLength(64); b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ReceiptId });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.SupplierId });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.AccountId });
        b.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptId, x.SupplierId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_supplier_refund_amount", "amount > 0");
            t.HasCheckConstraint("ck_supplier_refund_method", "method IN ('Cash', 'Bank')");
            t.HasCheckConstraint("ck_supplier_refund_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
        });
    }
}
internal sealed class SupplierRefundOutboxConfiguration : IEntityTypeConfiguration<SupplierRefundOutboxEvent>
{
    public void Configure(EntityTypeBuilder<SupplierRefundOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "supplier_refund_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.SupplierRefundId }).IsUnique();
        b.HasOne<SupplierRefund>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierRefundId }).OnDelete(DeleteBehavior.Restrict);
    }
}
