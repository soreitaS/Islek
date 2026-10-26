using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Islek.Infrastructure.Persistence;
internal sealed class MembershipAccessChangeConfiguration : IEntityTypeConfiguration<MembershipAccessChange>
{
    public void Configure(EntityTypeBuilder<MembershipAccessChange> b)
    {
        b.ToTable("membership_access_changes"); EntityMapping.TenantOwned(b);
        b.Property(x => x.MembershipId).HasColumnName("membership_id"); b.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
        b.Property(x => x.CreatedByName).HasColumnName("created_by_name").HasMaxLength(200).IsRequired();
        b.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500).IsRequired();
        b.Property(x => x.BeforeJson).HasColumnName("before_json").HasColumnType("jsonb").IsRequired();
        b.Property(x => x.AfterJson).HasColumnName("after_json").HasColumnType("jsonb").IsRequired();
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.MembershipId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.MembershipId, x.CreatedAtUtc });
    }
}
