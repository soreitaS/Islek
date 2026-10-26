using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class CashCountConfiguration : IEntityTypeConfiguration<CashCount>
{
    public void Configure(EntityTypeBuilder<CashCount> b)
    {
        PurchasingMapping.Map(b, "cash_counts");
        b.Property(x => x.Reason).HasMaxLength(500); b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.Property(x => x.MovementRevision).HasMaxLength(64); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.AccountId, x.OperationDate, x.Revision }).IsUnique();
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_cash_count_amount", "counted_amount BETWEEN 0 AND 1000000000 AND difference = counted_amount - expected_amount");
            t.HasCheckConstraint("ck_cash_count_reason", "difference = 0 OR (reason IS NOT NULL AND btrim(reason) <> '')");
            t.HasCheckConstraint("ck_cash_count_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND revision > 0");
        });
    }
}
internal sealed class CashCountOutboxConfiguration : IEntityTypeConfiguration<CashCountOutboxEvent>
{
    public void Configure(EntityTypeBuilder<CashCountOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "cash_count_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.CashCountId }).IsUnique();
        b.HasOne<CashCount>().WithMany().HasForeignKey(x => new { x.TenantId, x.CashCountId }).OnDelete(DeleteBehavior.Restrict);
    }
}
