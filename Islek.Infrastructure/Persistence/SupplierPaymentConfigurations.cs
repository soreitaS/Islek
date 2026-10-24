using Islek.Domain.Finance;
using Islek.Domain.Purchasing;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class SupplierPaymentConfiguration : IEntityTypeConfiguration<SupplierPayment>
{
    public void Configure(EntityTypeBuilder<SupplierPayment> b)
    {
        PurchasingMapping.Map(b, "supplier_payments");
        b.Property(x => x.AccountCode).HasMaxLength(64); b.Property(x => x.AccountName).HasMaxLength(200);
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.ReceiptNumber).HasMaxLength(40);
        b.Property(x => x.SupplierName).HasMaxLength(200); b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.RequestHash).HasMaxLength(64); b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ReceiptId });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.SupplierId });
        b.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptId, x.SupplierId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_supplier_payment_amount", "amount > 0");
            t.HasCheckConstraint("ck_supplier_payment_method", "method IN ('Cash', 'Card', 'Bank')");
            t.HasCheckConstraint("ck_supplier_payment_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
        });
    }
}
internal sealed class SupplierPaymentOutboxConfiguration : IEntityTypeConfiguration<SupplierPaymentOutboxEvent>
{
    public void Configure(EntityTypeBuilder<SupplierPaymentOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "supplier_payment_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.SupplierPaymentId }).IsUnique();
        b.HasOne<SupplierPayment>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierPaymentId }).OnDelete(DeleteBehavior.Restrict);
    }
}
