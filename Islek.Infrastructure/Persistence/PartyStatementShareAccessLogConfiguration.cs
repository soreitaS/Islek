using Islek.Domain.Parties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class PartyStatementShareAccessLogConfiguration : IEntityTypeConfiguration<PartyStatementShareAccessLog>
{
    public void Configure(EntityTypeBuilder<PartyStatementShareAccessLog> builder)
    {
        builder.ToTable("party_statement_share_access_logs", table => table.HasCheckConstraint(
            "ck_party_statement_share_access_outcome",
            "outcome IN ('Granted', 'Expired', 'Revoked', 'Rejected')"));
        EntityMapping.TenantOwned(builder);
        builder.Property(x => x.ShareLinkId).HasColumnName("share_link_id");
        builder.Property(x => x.AccessedAtUtc).HasColumnName("accessed_at_utc");
        builder.Property(x => x.Outcome).HasColumnName("outcome").HasMaxLength(32);
        builder.Property(x => x.ClientIp).HasColumnName("client_ip").HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.ShareLinkId, x.AccessedAtUtc });
        builder.HasOne<PartyStatementShareLink>().WithMany().HasForeignKey(x => new { x.TenantId, x.ShareLinkId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
