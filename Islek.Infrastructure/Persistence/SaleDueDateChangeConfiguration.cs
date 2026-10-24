using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class SaleDueDateChangeConfiguration : IEntityTypeConfiguration<SaleDueDateChange>
{
    public void Configure(EntityTypeBuilder<SaleDueDateChange> b)
    {
        PurchasingMapping.Map(b, "sale_due_date_changes");
        b.Property(x => x.CreatedByName).HasMaxLength(200); b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.RequestHash).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.SaleId, x.Revision }).IsUnique();
        b.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.SaleId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_due_change_values", "revision > 0 AND btrim(reason) <> '' AND due_date IS DISTINCT FROM previous_due_date");
            t.HasCheckConstraint("ck_due_change_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND (due_date IS NULL OR (due_date >= operation_date AND due_date <= DATE '2100-12-31'))");
        });
    }
}
