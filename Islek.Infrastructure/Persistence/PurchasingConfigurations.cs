using System.Text.RegularExpressions;
using Islek.Domain.Catalog;
using Islek.Domain.Inventory;
using Islek.Domain.Returns;
using Islek.Domain.Refunds;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal static class PurchasingMapping
{
    public static void Map<T>(EntityTypeBuilder<T> b, string table) where T : PostedEntity
    {
        b.ToTable(table);
        EntityMapping.TenantOwned(b);
        foreach (var property in b.Metadata.GetProperties())
        {
            if (property.Name is "Version" or "TenantId" or "Id" or "CreatedAtUtc" or "UpdatedAtUtc") continue;
            property.SetColumnName(Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
            if (property.ClrType == typeof(decimal)) { property.SetPrecision(24); property.SetScale(2); }
        }
    }
}
internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> b)
    {
        PurchasingMapping.Map(b, "goods_receipts");
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.Property(x => x.SupplierName).HasMaxLength(200); b.Property(x => x.SupplierCode).HasMaxLength(64);
        b.Property(x => x.Reference).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.SupplierId });
        b.HasOne<Party>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => new { x.TenantId, x.ReceiptId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => { t.HasCheckConstraint("ck_receipt_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount");
            t.HasCheckConstraint("ck_receipt_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0"); });
    }
}
internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> b)
    {
        PurchasingMapping.Map(b, "goods_receipt_lines");
        b.Property(x => x.Sku).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Unit).HasMaxLength(20);
        b.Property(x => x.Quantity).HasPrecision(18, 4); b.Property(x => x.UnitPrice).HasPrecision(18, 4);
        b.Property(x => x.TaxRate).HasPrecision(5, 2); b.Property(x => x.PriceMode).HasConversion<string>().HasMaxLength(20);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ReceiptId, x.ProductId });
        b.HasIndex(x => new { x.TenantId, x.ReceiptId, x.Position }).IsUnique();
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.ProductId });
        b.HasOne<Product>().WithMany().HasForeignKey(x => new { x.TenantId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => { t.HasCheckConstraint("ck_receipt_line_values", "quantity > 0 AND quantity <= 1000000 AND unit_price BETWEEN 0 AND 1000000000 AND tax_rate BETWEEN 0 AND 100 AND position > 0");
            t.HasCheckConstraint("ck_receipt_line_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount");
            t.HasCheckConstraint("ck_receipt_line_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')"); });
    }
}
internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        PurchasingMapping.Map(b, "stock_movements");
        b.HasIndex(x => new { x.TenantId, x.PurchaseReturnLineId }).IsUnique();
        b.HasOne<PurchaseReturnLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.PurchaseReturnLineId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.CountId }).IsUnique();
        b.HasOne<StockCount>().WithMany().HasForeignKey(x => new { x.TenantId, x.CountId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ReturnLineId }).IsUnique();
        b.HasOne<SaleReturnLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReturnLineId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Quantity).HasPrecision(18, 4);
        b.HasIndex(x => new { x.TenantId, x.ReceiptLineId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.SaleLineId }).IsUnique();
        b.HasOne<SaleLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.SaleLineId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ProductId });
        b.HasOne<GoodsReceiptLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptLineId, x.ProductId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("ck_stock_source_values",
            "(purchase_return_line_id IS NULL AND receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (purchase_return_line_id IS NULL AND receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (purchase_return_line_id IS NULL AND receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NOT NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (purchase_return_line_id IS NULL AND receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NOT NULL AND ((quantity > 0 AND net_cost >= 0) OR (purchase_return_line_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (purchase_return_line_id IS NULL AND quantity = 0 AND net_cost = 0))) OR (purchase_return_line_id IS NOT NULL AND receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity < 0 AND net_cost <= 0)"));
    }
}
internal sealed class PartyMovementConfiguration : IEntityTypeConfiguration<PartyMovement>
{
    public void Configure(EntityTypeBuilder<PartyMovement> b)
    {
        PurchasingMapping.Map(b, "party_movements");
        b.HasIndex(x => new { x.TenantId, x.CollectionId }).IsUnique();
        b.HasOne<Islek.Domain.Payments.CustomerCollection>().WithMany().HasForeignKey(x => new { x.TenantId, x.CollectionId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.OpeningBalanceId }).IsUnique();
        b.HasOne<Islek.Domain.Parties.PartyOpeningBalance>().WithMany().HasForeignKey(x => new { x.TenantId, x.OpeningBalanceId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PartyId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.PurchaseReturnId }).IsUnique();
        b.HasOne<PurchaseReturn>().WithMany().HasForeignKey(x => new { x.TenantId, x.PurchaseReturnId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.SupplierRefundId }).IsUnique();
        b.HasOne<SupplierRefund>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierRefundId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.SupplierPaymentId }).IsUnique();
        b.HasOne<SupplierPayment>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierPaymentId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.RefundId }).IsUnique();
        b.HasOne<SaleRefund>().WithMany().HasForeignKey(x => new { x.TenantId, x.RefundId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ReturnId }).IsUnique();
        b.HasOne<SaleReturn>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReturnId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.PaymentId }).IsUnique();
        b.HasOne<SalePayment>().WithMany().HasForeignKey(x => new { x.TenantId, x.PaymentId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.SaleId }).IsUnique();
        b.HasOne<Sale>().WithMany().HasForeignKey(x => new { x.TenantId, x.SaleId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.ReceiptId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.PartyId });
        b.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptId, x.PartyId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SupplierId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("ck_party_source_amount",
            "(collection_id IS NULL AND ((opening_balance_id IS NULL AND (((purchase_return_id IS NULL AND receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0) OR (purchase_return_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0)) AND supplier_refund_id IS NULL OR (supplier_refund_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND amount < 0))) OR (opening_balance_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND supplier_refund_id IS NULL AND amount <> 0))) OR (collection_id IS NOT NULL AND opening_balance_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND supplier_refund_id IS NULL AND amount < 0)"));
    }
}
internal sealed class ReceiptOutboxConfiguration : IEntityTypeConfiguration<ReceiptOutboxEvent>
{
    public void Configure(EntityTypeBuilder<ReceiptOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "receipt_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.ReceiptId }).IsUnique();
        b.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptId }).OnDelete(DeleteBehavior.Restrict);
    }
}
