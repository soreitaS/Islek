using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using System.Text.RegularExpressions;

namespace Islek.Infrastructure.Persistence;

internal sealed class SaleShareConfiguration : IEntityTypeConfiguration<SaleShareLink>
{
    public void Configure(EntityTypeBuilder<SaleShareLink> b)
    {
        b.ToTable("sale_share_links"); EntityMapping.TenantOwned(b);
        foreach (var p in b.Metadata.GetProperties()) if (p.Name is not ("Version" or "TenantId" or "Id" or "CreatedAtUtc" or "UpdatedAtUtc")) p.SetColumnName(Regex.Replace(p.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        b.Property(x => x.CreatedByName).HasMaxLength(200); b.Property(x => x.TokenHash).HasMaxLength(64); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.Property(x => x.TokenCiphertext).HasMaxLength(4096); b.Property(x => x.SnapshotJson).HasColumnType("jsonb");
        b.HasIndex(x => new { x.TenantId, x.TokenHash }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.SaleId, x.CreatedAtUtc });
        b.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.SaleId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("ck_sale_share_snapshot", "jsonb_typeof(snapshot_json) = 'object' AND octet_length(token_hash) = 64 AND octet_length(request_hash) = 64"));
    }
}
