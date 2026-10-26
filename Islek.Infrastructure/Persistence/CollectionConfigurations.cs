using Islek.Domain.Payments;
using Islek.Domain.Parties;
using Islek.Domain.Finance;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace Islek.Infrastructure.Persistence;
internal sealed class CustomerCollectionConfiguration : IEntityTypeConfiguration<CustomerCollection>
{
    public void Configure(EntityTypeBuilder<CustomerCollection> b)
    {
        PurchasingMapping.Map(b,"customer_collections");
        b.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.CustomerName).HasMaxLength(200); b.Property(x => x.AccountCode).HasMaxLength(64);
        b.Property(x => x.Reference).HasMaxLength(200); b.Property(x => x.RequestHash).HasMaxLength(64); b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.CustomerId }); b.HasAlternateKey(x => new { x.TenantId, x.Id, x.AccountId });
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasOne<Party>().WithMany().HasForeignKey(x => new { x.TenantId, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_collection_amount", "amount > 0 AND amount <= 1000000000 AND method IN ('Cash','Card','Bank')");
            t.HasCheckConstraint("ck_collection_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
        });
    }
}
internal sealed class CollectionAllocationConfiguration : IEntityTypeConfiguration<CollectionAllocation>
{
    public void Configure(EntityTypeBuilder<CollectionAllocation> b)
    {
        PurchasingMapping.Map(b,"collection_allocations"); b.Property(x => x.DocumentNumber).HasMaxLength(40);
        b.HasOne<CustomerCollection>().WithMany().HasForeignKey(x => new { x.TenantId, x.CollectionId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.SaleId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PartyOpeningBalance>().WithMany().HasForeignKey(x => new { x.TenantId, x.OpeningBalanceId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.PartyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SalePayment>().WithMany().HasForeignKey(x => new { x.TenantId, x.SalePaymentId, x.CustomerId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.CollectionId, x.SaleId }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.CollectionId, x.OpeningBalanceId }).IsUnique();
        b.ToTable(t => t.HasCheckConstraint("ck_collection_allocation", "amount > 0 AND ((sale_id IS NOT NULL AND sale_payment_id IS NOT NULL AND opening_balance_id IS NULL) OR (sale_id IS NULL AND sale_payment_id IS NULL AND opening_balance_id IS NOT NULL))"));
    }
}
internal sealed class CollectionOutboxConfiguration : IEntityTypeConfiguration<CollectionOutboxEvent>
{
    public void Configure(EntityTypeBuilder<CollectionOutboxEvent> b)
    {
        PurchasingMapping.Map(b,"collection_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.CollectionId }).IsUnique(); b.HasOne<CustomerCollection>().WithMany().HasForeignKey(x => new { x.TenantId, x.CollectionId }).OnDelete(DeleteBehavior.Restrict);
    }
}
