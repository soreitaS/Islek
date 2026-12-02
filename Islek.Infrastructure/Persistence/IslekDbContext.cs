using Islek.Domain.Catalog;
using Islek.Domain.Finance;
using Islek.Domain.Inventory;
using Islek.Domain.Returns;
using Islek.Domain.Refunds;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Domain.Purchasing;
using Islek.Domain.Common;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Persistence;

public sealed class IslekDbContext : DbContext
{
    public Guid? CurrentTenantId { get; }
    public Guid? CurrentUserId { get; }
    public DbSet<CustomerWorkState> CustomerWorkStates => Set<CustomerWorkState>();
    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();
    public DbSet<CustomerPaymentPromise> CustomerPaymentPromises => Set<CustomerPaymentPromise>();
    public DbSet<CustomerPromiseRevision> CustomerPromiseRevisions => Set<CustomerPromiseRevision>();
    public DbSet<CustomerFollowUp> CustomerFollowUps => Set<CustomerFollowUp>();
    public DbSet<CustomerWorkCommand> CustomerWorkCommands => Set<CustomerWorkCommand>();
    public DbSet<CustomerReminderAttempt> CustomerReminderAttempts => Set<CustomerReminderAttempt>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnLine> PurchaseReturnLines => Set<PurchaseReturnLine>();
    public DbSet<PurchaseReturnOutboxEvent> PurchaseReturnOutbox => Set<PurchaseReturnOutboxEvent>();
    public DbSet<BusinessExpense> BusinessExpenses => Set<BusinessExpense>();
    public DbSet<ExpenseOutboxEvent> ExpenseOutbox => Set<ExpenseOutboxEvent>();
    public DbSet<PosCommissionExpense> PosCommissionExpenses => Set<PosCommissionExpense>();
    public DbSet<AccountTransfer> AccountTransfers => Set<AccountTransfer>();
    public DbSet<TransferOutboxEvent> TransferOutbox => Set<TransferOutboxEvent>();
    public DbSet<CashCount> CashCounts => Set<CashCount>();
    public DbSet<CashCountOutboxEvent> CashCountOutbox => Set<CashCountOutboxEvent>();
    public DbSet<FinancialAccount> FinancialAccounts => Set<FinancialAccount>();
    public DbSet<AccountMovement> AccountMovements => Set<AccountMovement>();
    public DbSet<AccountOutboxEvent> AccountOutbox => Set<AccountOutboxEvent>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<UserAccount> Users => Set<UserAccount>();
    public DbSet<MembershipAccessChange> MembershipAccessChanges => Set<MembershipAccessChange>();
    public DbSet<TenantMembership> Memberships => Set<TenantMembership>();
    public DbSet<ProductCardChange> ProductCardChanges => Set<ProductCardChange>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<CardImport> CardImports => Set<CardImport>();
    public DbSet<PartyOpeningBalance> PartyOpeningBalances => Set<PartyOpeningBalance>();
    public DbSet<PartyOpeningOutboxEvent> PartyOpeningOutbox => Set<PartyOpeningOutboxEvent>();
    public DbSet<Party> Parties => Set<Party>();
    public DbSet<SaleReturn> SaleReturns => Set<SaleReturn>();
    public DbSet<SaleReturnLine> SaleReturnLines => Set<SaleReturnLine>();
    public DbSet<ReturnOutboxEvent> ReturnOutbox => Set<ReturnOutboxEvent>();
    public DbSet<SupplierRefund> SupplierRefunds => Set<SupplierRefund>();
    public DbSet<SupplierRefundOutboxEvent> SupplierRefundOutbox => Set<SupplierRefundOutboxEvent>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<SupplierPaymentOutboxEvent> SupplierPaymentOutbox => Set<SupplierPaymentOutboxEvent>();
    public DbSet<SaleRefund> SaleRefunds => Set<SaleRefund>();
    public DbSet<RefundOutboxEvent> RefundOutbox => Set<RefundOutboxEvent>();
    public DbSet<CustomerCollection> CustomerCollections => Set<CustomerCollection>();
    public DbSet<CollectionAllocation> CollectionAllocations => Set<CollectionAllocation>();
    public DbSet<CollectionOutboxEvent> CollectionOutbox => Set<CollectionOutboxEvent>();
    public DbSet<SalePayment> SalePayments => Set<SalePayment>();
    public DbSet<PaymentOutboxEvent> PaymentOutbox => Set<PaymentOutboxEvent>();
    public DbSet<SaleShareLink> SaleShareLinks => Set<SaleShareLink>();
    public DbSet<PartyStatementShareLink> PartyStatementShareLinks => Set<PartyStatementShareLink>();
    public DbSet<PartyStatementShareAccessLog> PartyStatementShareAccessLogs => Set<PartyStatementShareAccessLog>();
    public DbSet<SaleDueDateChange> SaleDueDateChanges => Set<SaleDueDateChange>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<SaleOutboxEvent> SaleOutbox => Set<SaleOutboxEvent>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<StockCountOutboxEvent> StockCountOutbox => Set<StockCountOutboxEvent>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<PartyMovement> PartyMovements => Set<PartyMovement>();
    public DbSet<ReceiptOutboxEvent> ReceiptOutbox => Set<ReceiptOutboxEvent>();

    public IslekDbContext(DbContextOptions<IslekDbContext> options, ITenantContext tenantContext, IUserContext? userContext = null)
        : base(options)
    {
        CurrentTenantId = tenantContext.TenantId is { } id && id != Guid.Empty ? id : null;
        CurrentUserId = userContext?.UserId is { } userId && userId != Guid.Empty ? userId : null;
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(new TenantConnectionInterceptor(CurrentTenantId, CurrentUserId));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("islek");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IslekDbContext).Assembly);
        modelBuilder.Entity<CustomerWorkState>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CustomerContact>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CustomerPaymentPromise>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CustomerPromiseRevision>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CustomerFollowUp>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CustomerWorkCommand>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CustomerReminderAttempt>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CardImport>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PurchaseReturn>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PurchaseReturnLine>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PurchaseReturnOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<BusinessExpense>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<ExpenseOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PosCommissionExpense>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<AccountTransfer>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<TransferOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CashCount>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CashCountOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<FinancialAccount>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<AccountMovement>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<AccountOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<StockCount>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<StockCountOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SupplierRefund>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SupplierRefundOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SupplierPayment>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SupplierPaymentOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SaleRefund>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<RefundOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SaleReturn>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SaleReturnLine>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<ReturnOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CustomerCollection>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CollectionAllocation>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<CollectionOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SalePayment>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PaymentOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SaleShareLink>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PartyStatementShareLink>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PartyStatementShareAccessLog>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SaleDueDateChange>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<Sale>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SaleLine>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<SaleOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<GoodsReceipt>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<GoodsReceiptLine>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<StockMovement>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PartyMovement>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<ReceiptOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<Tenant>().HasQueryFilter(x => CurrentTenantId.HasValue && x.Id == CurrentTenantId);
        modelBuilder.Entity<MembershipAccessChange>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<TenantMembership>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<ProductCardChange>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<Product>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PartyOpeningBalance>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<PartyOpeningOutboxEvent>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<Party>().HasQueryFilter(x => CurrentTenantId.HasValue && x.TenantId == CurrentTenantId);
        modelBuilder.Entity<UserAccount>().HasQueryFilter(x =>
            Memberships.Any(m => m.UserId == x.Id && m.TenantId == CurrentTenantId));
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ValidateAndStampChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ValidateAndStampChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void ValidateAndStampChanges()
    {
        var changes = ChangeTracker.Entries<Entity>()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray();
        if (changes.Length == 0)
            return;
        if (CurrentTenantId is not { } tenantId)
            throw new InvalidOperationException("Veri yazmak için doğrulanmış işletme bağlamı gereklidir.");

        foreach (var entry in changes)
        {
            if (entry.Entity is SaleShareLink or PartyStatementShareLink && (entry.State == EntityState.Deleted ||
                (entry.State == EntityState.Modified && entry.Properties.Any(p => p.IsModified && p.Metadata.Name != nameof(SaleShareLink.RevokedAtUtc)))))
                throw new InvalidOperationException("Paylaşım kaydında yalnızca iptal zamanı değiştirilebilir.");
            if (entry.Entity is PartyStatementShareAccessLog && entry.State != EntityState.Added)
                throw new InvalidOperationException("Erişim kayıtları değiştirilemez veya silinemez.");
            if (entry.Entity is PostedEntity && entry.State != EntityState.Added)
                throw new InvalidOperationException("Kesinleşmiş belgeler ve hareketler değiştirilemez/silinemez.");
            if (entry.Entity is Tenant tenant && tenant.Id != tenantId)
                throw new InvalidOperationException("Başka işletmeye ait kayıt değiştirilemez.");
            if (entry.Entity is TenantEntity owned && (owned.TenantId != tenantId ||
                (entry.State != EntityState.Added && entry.OriginalValues.GetValue<Guid>(nameof(TenantEntity.TenantId)) != tenantId)))
                throw new InvalidOperationException("Başka işletmeye ait kayıt değiştirilemez.");

            // Ortak kullanıcı kimlikleri yalnızca ayrı kimlik/onboarding akışıyla yönetilir.
            if (entry.Entity is UserAccount && entry.State != EntityState.Added)
                throw new InvalidOperationException("Ortak kullanıcı kimliği işletme veri bağlamından değiştirilemez.");
            if (entry.Entity is UserAccount user && !changes.Any(x => x.State == EntityState.Added &&
                    x.Entity is TenantMembership membership && membership.TenantId == tenantId && membership.UserId == user.Id))
                throw new InvalidOperationException("Yeni kullanıcı için aynı işlemde işletme üyeliği gereklidir.");

            if (entry.State == EntityState.Added)
                entry.Property(x => x.CreatedAtUtc).CurrentValue = DateTimeOffset.UtcNow;
            else
                entry.Property(x => x.CreatedAtUtc).IsModified = false;
            if (entry.State != EntityState.Deleted)
                entry.Property(x => x.UpdatedAtUtc).CurrentValue = DateTimeOffset.UtcNow;
        }
    }
}
