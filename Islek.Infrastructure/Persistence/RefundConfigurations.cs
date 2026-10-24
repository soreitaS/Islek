using Islek.Domain.Finance;
using Islek.Domain.Refunds;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class SaleRefundConfiguration : IEntityTypeConfiguration<SaleRefund>
{
    public void Configure(EntityTypeBuilder<SaleRefund> b)
    {
        PurchasingMapping.Map(b, "sale_refunds");
        b.Property(x => x.AccountCode).HasMaxLength(64); b.Property(x => x.AccountName).HasMaxLength(200);
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.SaleNumber).HasMaxLength(40);
        b.Property(x => x.CustomerName).HasMaxLength(200); b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.RequestHash).HasMaxLength(64); b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.SaleId });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.CustomerId });
        b.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.SaleId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_refund_amount", "amount > 0");
            t.HasCheckConstraint("ck_refund_method", "method IN ('Cash', 'Card', 'Bank')");
            t.HasCheckConstraint("ck_refund_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
        });
    }
}
internal sealed class RefundOutboxConfiguration : IEntityTypeConfiguration<RefundOutboxEvent>
{
    public void Configure(EntityTypeBuilder<RefundOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "refund_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.RefundId }).IsUnique();
        b.HasOne<SaleRefund>().WithMany().HasForeignKey(x => new { x.TenantId, x.RefundId }).OnDelete(DeleteBehavior.Restrict);
    }
}
