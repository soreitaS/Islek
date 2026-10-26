using Islek.Domain.Payments;
using Islek.Domain.Refunds;
using Islek.Domain.Purchasing;
using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal sealed class FinancialAccountConfiguration : IEntityTypeConfiguration<FinancialAccount>
{
    public void Configure(EntityTypeBuilder<FinancialAccount> b)
    {
        PurchasingMapping.Map(b, "financial_accounts");
        b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16); b.Property(x => x.CurrencyCode).HasMaxLength(3);
        b.Property(x => x.CreatedByName).HasMaxLength(200); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_account_kind", "kind IN ('Cash', 'Bank', 'Pos') AND currency_code = 'TRY'");
            t.HasCheckConstraint("ck_account_date", "opening_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
            t.HasCheckConstraint("ck_account_text", "btrim(code) <> '' AND btrim(name) <> ''");
        });
    }
}
internal sealed class AccountMovementConfiguration : IEntityTypeConfiguration<AccountMovement>
{
    public void Configure(EntityTypeBuilder<AccountMovement> b)
    {
        PurchasingMapping.Map(b, "account_movements");
        b.Property(x => x.Source).HasMaxLength(32); b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => new { x.TenantId, x.CollectionId }).IsUnique();
        b.HasOne<Islek.Domain.Payments.CustomerCollection>().WithMany().HasForeignKey(x => new { x.TenantId, x.CollectionId, x.AccountId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.AccountId, x.Source }).IsUnique().HasFilter("source = 'Opening'");
        b.HasIndex(x => new { x.TenantId, x.AccountId, x.OperationDate });
        b.HasIndex(x => new { x.TenantId, x.ExpenseId }).IsUnique();
        b.HasOne<BusinessExpense>().WithMany().HasForeignKey(x => new { x.TenantId, x.ExpenseId, x.AccountId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.TransferOutId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.TransferInId }).IsUnique();
        b.HasOne<AccountTransfer>().WithMany().HasForeignKey(x => new { x.TenantId, x.TransferOutId, x.AccountId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.SourceAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AccountTransfer>().WithMany().HasForeignKey(x => new { x.TenantId, x.TransferInId, x.AccountId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.TargetAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.PaymentId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.RefundId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.SupplierRefundId }).IsUnique();
        b.HasOne<SupplierRefund>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierRefundId, x.AccountId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.SupplierPaymentId }).IsUnique();
        b.HasOne<SalePayment>().WithMany().HasForeignKey(x => new { x.TenantId, x.PaymentId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SaleRefund>().WithMany().HasForeignKey(x => new { x.TenantId, x.RefundId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SupplierPayment>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierPaymentId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_account_movement_source", "(collection_id IS NULL AND (((((((source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)) AND transfer_out_id IS NULL AND transfer_in_id IS NULL) OR (source = 'TransferOut' AND transfer_out_id IS NOT NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'TransferIn' AND transfer_in_id IS NOT NULL AND transfer_out_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0)) AND expense_id IS NULL) OR (source = 'BusinessExpense' AND expense_id IS NOT NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0)) AND supplier_refund_id IS NULL OR (source = 'SupplierRefund' AND supplier_refund_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND expense_id IS NULL AND amount > 0))) OR (source = 'CustomerCollection' AND collection_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND supplier_refund_id IS NULL AND expense_id IS NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND amount > 0)");
            t.HasCheckConstraint("ck_account_movement_amount", "source <> 'Opening' OR amount BETWEEN -1000000000 AND 1000000000");
            t.HasCheckConstraint("ck_account_movement_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
        });
    }
}
internal sealed class AccountOutboxConfiguration : IEntityTypeConfiguration<AccountOutboxEvent>
{
    public void Configure(EntityTypeBuilder<AccountOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "account_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.AccountId }).IsUnique();
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AccountTransferConfiguration : IEntityTypeConfiguration<AccountTransfer>
{
    public void Configure(EntityTypeBuilder<AccountTransfer> b)
    {
        PurchasingMapping.Map(b, "account_transfers");
        b.Ignore(x => x.NetAmount);
        b.Property(x => x.CommissionAmount).HasDefaultValue(0m);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.CommissionAmount, x.OperationDate });
        b.Property(x => x.SourceCode).HasMaxLength(64); b.Property(x => x.SourceName).HasMaxLength(200);
        b.Property(x => x.TargetCode).HasMaxLength(64); b.Property(x => x.TargetName).HasMaxLength(200);
        b.Property(x => x.CurrencyCode).HasMaxLength(3); b.Property(x => x.Number).HasMaxLength(40);
        b.Property(x => x.Description).HasMaxLength(500); b.Property(x => x.CreatedByName).HasMaxLength(200); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.SourceAccountId });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.TargetAccountId });
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.SourceAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.TargetAccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_transfer_commission", "commission_amount >= 0 AND commission_amount < amount");
            t.HasCheckConstraint("ck_transfer_amount", "amount > 0 AND amount <= 1000000000 AND currency_code = 'TRY'");
            t.HasCheckConstraint("ck_transfer_accounts", "source_account_id <> target_account_id");
            t.HasCheckConstraint("ck_transfer_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
        });
    }
}
internal sealed class TransferOutboxConfiguration : IEntityTypeConfiguration<TransferOutboxEvent>
{
    public void Configure(EntityTypeBuilder<TransferOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "transfer_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.TransferId }).IsUnique();
        b.HasOne<AccountTransfer>().WithMany().HasForeignKey(x => new { x.TenantId, x.TransferId }).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PosCommissionExpenseConfiguration : IEntityTypeConfiguration<PosCommissionExpense>
{
    public void Configure(EntityTypeBuilder<PosCommissionExpense> b)
    {
        PurchasingMapping.Map(b, "pos_commission_expenses");
        b.HasIndex(x => new { x.TenantId, x.TransferId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OperationDate, x.Id });
        b.HasOne<AccountTransfer>().WithMany().HasForeignKey(x => new { x.TenantId, x.TransferId, x.Amount, x.OperationDate })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CommissionAmount, x.OperationDate }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_pos_commission_amount", "amount > 0 AND amount <= 1000000000");
            t.HasCheckConstraint("ck_pos_commission_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
        });
    }
}

internal sealed class BusinessExpenseConfiguration : IEntityTypeConfiguration<BusinessExpense>
{
    public void Configure(EntityTypeBuilder<BusinessExpense> b)
    {
        PurchasingMapping.Map(b, "business_expenses");
        b.Property(x => x.AccountCode).HasMaxLength(64); b.Property(x => x.AccountName).HasMaxLength(200);
        b.Property(x => x.CurrencyCode).HasMaxLength(3); b.Property(x => x.Category).HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.Number).HasMaxLength(40); b.Property(x => x.Description).HasMaxLength(500); b.Property(x => x.Reference).HasMaxLength(200);
        b.Property(x => x.CreatedByName).HasMaxLength(200); b.Property(x => x.RequestHash).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.Year, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OperationDate, x.Id });
        b.HasIndex(x => new { x.TenantId, x.Category, x.OperationDate });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.AccountId });
        b.HasOne<FinancialAccount>().WithMany().HasForeignKey(x => new { x.TenantId, x.AccountId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CreatedByUserId })
            .HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_expense_amount", "amount > 0 AND amount <= 1000000000 AND currency_code = 'TRY'");
            t.HasCheckConstraint("ck_expense_category", "category IN ('Rent','Electricity','Water','Internet','Shipping','Personnel','Maintenance','Other')");
            t.HasCheckConstraint("ck_expense_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
            t.HasCheckConstraint("ck_expense_description", "btrim(description) <> ''");
        });
    }
}
internal sealed class ExpenseOutboxConfiguration : IEntityTypeConfiguration<ExpenseOutboxEvent>
{
    public void Configure(EntityTypeBuilder<ExpenseOutboxEvent> b)
    {
        PurchasingMapping.Map(b, "expense_outbox"); b.Property(x => x.EventType).HasMaxLength(64);
        b.HasIndex(x => new { x.TenantId, x.ExpenseId }).IsUnique();
        b.HasOne<BusinessExpense>().WithMany().HasForeignKey(x => new { x.TenantId, x.ExpenseId }).OnDelete(DeleteBehavior.Restrict);
    }
}
