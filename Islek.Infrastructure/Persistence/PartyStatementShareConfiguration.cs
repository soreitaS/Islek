using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class PartyStatementShareConfiguration : IEntityTypeConfiguration<PartyStatementShareLink>
{
    public void Configure(EntityTypeBuilder<PartyStatementShareLink> builder)
    {
        builder.ToTable("party_statement_share_links", table => table.HasCheckConstraint("ck_party_statement_share_scope",
            "period_from <= period_to AND valid_for_days IN (1, 7, 30) AND token_hash ~ '^[0-9A-F]{64}$'"));
        EntityMapping.TenantOwned(builder);
        builder.Property(x => x.PartyId).HasColumnName("party_id");
        builder.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(x => x.From).HasColumnName("period_from");
        builder.Property(x => x.To).HasColumnName("period_to");
        builder.Property(x => x.ValidForDays).HasColumnName("valid_for_days");
        builder.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
        builder.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
        builder.Property(x => x.TokenHash).HasColumnName("token_hash").HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.TokenHash }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.PartyId, x.CreatedAtUtc });
        builder.HasOne<Party>().WithMany().HasForeignKey(x => new { x.TenantId, x.PartyId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
    }
}
