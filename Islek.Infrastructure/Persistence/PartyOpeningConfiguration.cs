using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;
internal sealed class PartyOpeningConfiguration : IEntityTypeConfiguration<PartyOpeningBalance>
{
    public void Configure(EntityTypeBuilder<PartyOpeningBalance> b)
    {
        PurchasingMapping.Map(b, "party_opening_balances");
        b.Property(x => x.Side).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Reason).HasMaxLength(500);
        b.Property(x => x.RequestHash).HasMaxLength(64); b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.PartyId });
        b.HasIndex(x => new { x.TenantId, x.PartyId, x.Side, x.Revision }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasOne<Party>().WithMany().HasForeignKey(x => new { x.TenantId, x.PartyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_party_opening_amount", "balance BETWEEN -1000000000 AND 1000000000 AND movement_amount <> 0 AND side IN ('Customer', 'Supplier')");
            t.HasCheckConstraint("ck_party_opening_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND revision > 0 AND sequence > 0");
            t.HasCheckConstraint("ck_party_opening_text", "btrim(reason) <> ''");
        });
    }
}
internal sealed class PartyOpeningOutboxConfiguration : IEntityTypeConfiguration<PartyOpeningOutboxEvent>
{
    public void Configure(EntityTypeBuilder<PartyOpeningOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "party_opening_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.OpeningBalanceId }).IsUnique();
        b.HasOne<PartyOpeningBalance>().WithMany().HasForeignKey(x => new { x.TenantId, x.OpeningBalanceId }).OnDelete(DeleteBehavior.Restrict);
    }
}
