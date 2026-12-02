using System.Data;
using Islek.Domain.Payments;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Parties;

public enum StatementEntryType { Sale, Payment, GoodsReceipt, SaleReturn, SaleRefund, SupplierPayment, PurchaseReturn, SupplierRefund, OpeningBalance, CustomerCollection }
public sealed record StatementEntry(Guid MovementId, Guid DocumentId, string DocumentNumber, StatementEntryType Type,
    DateOnly OperationDate, DateTimeOffset RecordedAtUtc, string? Reference, string? RelatedSaleNumber,
    string? RelatedReceiptNumber, PaymentMethod? PaymentMethod, decimal Amount, decimal Debit, decimal Credit, decimal Balance);
public sealed record PartyStatement(Guid PartyId, string Code, string Name, string CurrencyCode, DateOnly? From, DateOnly? To,
    decimal OpeningBalance, decimal DebitTotal, decimal CreditTotal, decimal ClosingBalance, decimal PageOpeningBalance,
    int TotalCount, int Offset, int Limit, bool HasMore, List<StatementEntry> Entries);

public sealed class PartyStatementQuery(IslekDbContext db)
{
    public async Task<PartyStatement?> ReadAsync(Guid partyId, DateOnly? from = null, DateOnly? to = null,
        int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (offset < 0 || limit is < 1 or > 100 || (from.HasValue && to.HasValue && from > to))
            throw new ArgumentException("Tarih aralığı veya sayfalama geçersiz.");
        // All totals and rows in one response observe the same database snapshot.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == partyId, ct);
        if (party is null) return null;
        var all = Movements(partyId);
        var opening = from.HasValue ? await all.Where(x => x.OperationDate < from.Value).SumAsync(x => (decimal?)x.Amount, ct) ?? 0 : 0;
        var period = all;
        if (from.HasValue) period = period.Where(x => x.OperationDate >= from.Value);
        if (to.HasValue) period = period.Where(x => x.OperationDate <= to.Value);
        var totals = await period.GroupBy(x => 1).Select(g => new
        {
            Count = g.Count(), Debit = g.Sum(x => x.Amount > 0 ? x.Amount : 0), Credit = g.Sum(x => x.Amount < 0 ? -x.Amount : 0)
        }).SingleOrDefaultAsync(ct);
        var ordered = Order(period);
        var preceding = offset > 0 ? await ordered.Take(offset).SumAsync(x => (decimal?)x.Amount, ct) ?? 0 : 0;
        var rows = await ordered.Skip(offset).Take(limit).ToListAsync(ct);
        var balance = opening + preceding;
        var entries = rows.Select(x => new StatementEntry(x.MovementId, x.DocumentId, x.DocumentNumber, x.Type,
            x.OperationDate, x.RecordedAtUtc, x.Reference, x.RelatedSaleNumber, x.RelatedReceiptNumber, x.PaymentMethod is null ? null : Enum.Parse<PaymentMethod>(x.PaymentMethod),
            x.Amount, Math.Max(0, x.Amount), Math.Max(0, -x.Amount), balance += x.Amount)).ToList();
        await transaction.CommitAsync(ct);
        var count = totals?.Count ?? 0; var debit = totals?.Debit ?? 0; var credit = totals?.Credit ?? 0;
        return new(party.Id, party.Code, party.Name, "TRY", from, to, opening, debit, credit, opening + debit - credit,
            opening + preceding, count, offset, limit, (long)offset + rows.Count < count, entries);
    }
    public async Task CheckPublicMovementLimitAsync(Guid partyId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        await CheckPublicMovementLimit(Period(Movements(partyId), from, to), ct);
    }

    public async Task<PublicPartyStatement?> ReadPublicAsync(Guid partyId, DateOnly from, DateOnly to, DateOnly today,
        DateTimeOffset calculatedAt, DateTimeOffset expiresAt, int page, CancellationToken ct)
    {
        if (!PublicStatementLimits.IncludesPeriod(from, to))
            throw new PublicStatementLimitException($"Ekstre dönemi en fazla {PublicStatementLimits.MaxDays} takvim günü olabilir.");
        if (page is < 1 or > PublicStatementLimits.MaxPage)
            throw new ArgumentOutOfRangeException(nameof(page));

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var party = await db.Parties.AsNoTracking().Where(x => x.Id == partyId && !x.IsGeneralCustomer)
            .Select(x => x.Name).SingleOrDefaultAsync(ct);
        var business = await db.Tenants.AsNoTracking().Select(x => x.Name).SingleOrDefaultAsync(ct);
        if (party is null || business is null) return null;

        var all = Movements(partyId);
        var period = Period(all, from, to);
        var count = await CheckPublicMovementLimit(period, ct);
        var offset = (page - 1) * PublicStatementLimits.PageSize;
        if (page > 1 && offset >= count) return null;

        var opening = await all.Where(x => x.OperationDate < from).SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var totals = await period.GroupBy(_ => 1).Select(g => new
        {
            Debit = g.Sum(x => x.Amount > 0 ? x.Amount : 0), Credit = g.Sum(x => x.Amount < 0 ? -x.Amount : 0)
        }).SingleOrDefaultAsync(ct);
        var debit = totals?.Debit ?? 0;
        var credit = totals?.Credit ?? 0;
        var closing = opening + debit - credit;
        var current = to == today ? closing : await all.Where(x => x.OperationDate <= today).SumAsync(x => (decimal?)x.Amount, ct) ?? 0;

        var ordered = Order(period);
        var preceding = offset == 0 ? 0 : await ordered.Take(offset).SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        var rows = await ordered.Skip(offset).Take(PublicStatementLimits.PageSize)
            .Select(x => new { x.OperationDate, x.Type, x.DocumentNumber, x.Amount }).ToListAsync(ct);
        var balance = opening + preceding;
        var entries = rows.Select(x => new PublicStatementEntry(x.OperationDate, x.Type, x.DocumentNumber,
            Math.Max(0, x.Amount), Math.Max(0, -x.Amount), balance += x.Amount)).ToArray();
        await transaction.CommitAsync(ct);
        return new(business, party, "TRY", from, to, expiresAt, opening, debit, credit, closing,
            today, current, calculatedAt, opening + preceding, offset + entries.Length < count, entries);
    }

    private static IQueryable<SourceRow> Period(IQueryable<SourceRow> rows, DateOnly from, DateOnly to) =>
        rows.Where(x => x.OperationDate >= from && x.OperationDate <= to);

    private static IOrderedQueryable<SourceRow> Order(IQueryable<SourceRow> rows) => rows.OrderBy(x => x.OperationDate)
        .ThenBy(x => x.Type == StatementEntryType.OpeningBalance ? 0 : 1).ThenBy(x => x.RecordedAtUtc).ThenBy(x => x.MovementId);

    private static async Task<int> CheckPublicMovementLimit(IQueryable<SourceRow> period, CancellationToken ct)
    {
        var count = await period.Take(PublicStatementLimits.MaxMovements + 1).CountAsync(ct);
        if (count > PublicStatementLimits.MaxMovements)
            throw new PublicStatementLimitException($"Paylaşım dönemi {PublicStatementLimits.MaxMovements:N0} hareketi aşıyor. Daha kısa bir dönem seçin.");
        return count;
    }

    private IQueryable<SourceRow> Movements(Guid partyId)
    {
        var movements = db.PartyMovements.AsNoTracking().Where(x => x.PartyId == partyId);
        var sales = from m in movements
            join s in db.Sales.AsNoTracking() on new { m.TenantId, Id = m.SaleId } equals new { s.TenantId, Id = (Guid?)s.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = s.Id, DocumentNumber = s.Number, Type = StatementEntryType.Sale,
                OperationDate = s.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = s.Reference, Amount = m.Amount, RelatedSaleNumber = null, RelatedReceiptNumber = null, PaymentMethod = null };
        var payments = from m in movements
            join p in db.SalePayments.AsNoTracking() on new { m.TenantId, Id = m.PaymentId } equals new { p.TenantId, Id = (Guid?)p.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = p.Id, DocumentNumber = p.Number, Type = StatementEntryType.Payment,
                OperationDate = p.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = p.Reference, Amount = m.Amount,
                RelatedSaleNumber = p.SaleNumber, RelatedReceiptNumber = null, PaymentMethod = p.Method == PaymentMethod.Cash ? "Cash" : p.Method == PaymentMethod.Card ? "Card" : "Bank" };
        var receipts = from m in movements
            join r in db.GoodsReceipts.AsNoTracking() on new { m.TenantId, Id = m.ReceiptId } equals new { r.TenantId, Id = (Guid?)r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentNumber = r.Number, Type = StatementEntryType.GoodsReceipt,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = r.Reference, Amount = m.Amount, RelatedSaleNumber = null, RelatedReceiptNumber = null, PaymentMethod = null };
        var returns = from m in movements
            join r in db.SaleReturns.AsNoTracking() on new { m.TenantId, Id = m.ReturnId } equals new { r.TenantId, Id = (Guid?)r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentNumber = r.Number, Type = StatementEntryType.SaleReturn,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = r.Reason, Amount = m.Amount, RelatedSaleNumber = r.SaleNumber, RelatedReceiptNumber = null, PaymentMethod = null };
        var refunds = from m in movements
            join r in db.SaleRefunds.AsNoTracking() on new { m.TenantId, Id = m.RefundId } equals new { r.TenantId, Id = (Guid?)r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentNumber = r.Number, Type = StatementEntryType.SaleRefund,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = r.Reference, Amount = m.Amount,
                RelatedSaleNumber = r.SaleNumber, RelatedReceiptNumber = null, PaymentMethod = r.Method == PaymentMethod.Cash ? "Cash" : r.Method == PaymentMethod.Card ? "Card" : "Bank" };
        var supplierPayments = from m in movements
            join p in db.SupplierPayments.AsNoTracking() on new { m.TenantId, Id = m.SupplierPaymentId } equals new { p.TenantId, Id = (Guid?)p.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = p.Id, DocumentNumber = p.Number, Type = StatementEntryType.SupplierPayment,
                OperationDate = p.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = p.Reference, Amount = m.Amount,
                RelatedSaleNumber = null, RelatedReceiptNumber = p.ReceiptNumber, PaymentMethod = p.Method == PaymentMethod.Cash ? "Cash" : p.Method == PaymentMethod.Card ? "Card" : "Bank" };
        var purchaseReturns = from m in movements
            join r in db.PurchaseReturns.AsNoTracking() on new { m.TenantId, Id = m.PurchaseReturnId } equals new { r.TenantId, Id = (Guid?)r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentNumber = r.Number, Type = StatementEntryType.PurchaseReturn,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = r.Reason, Amount = m.Amount,
                RelatedSaleNumber = null, RelatedReceiptNumber = r.ReceiptNumber, PaymentMethod = null };
        var supplierRefunds = from m in movements
            join r in db.SupplierRefunds.AsNoTracking() on new { m.TenantId, Id = m.SupplierRefundId } equals new { r.TenantId, Id = (Guid?)r.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = r.Id, DocumentNumber = r.Number, Type = StatementEntryType.SupplierRefund,
                OperationDate = r.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = r.Reference, Amount = m.Amount,
                RelatedSaleNumber = null, RelatedReceiptNumber = r.ReceiptNumber, PaymentMethod = r.Method == PaymentMethod.Cash ? "Cash" : "Bank" };
        var openings = from m in movements
            join o in db.PartyOpeningBalances.AsNoTracking() on new { m.TenantId, Id = m.OpeningBalanceId } equals new { o.TenantId, Id = (Guid?)o.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = o.Id, DocumentNumber = o.Number, Type = StatementEntryType.OpeningBalance,
                OperationDate = o.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = o.Reason, Amount = m.Amount,
                RelatedSaleNumber = null, RelatedReceiptNumber = null, PaymentMethod = null };
        var collections = from m in movements
            join c in db.CustomerCollections.AsNoTracking() on new { m.TenantId, Id = m.CollectionId } equals new { c.TenantId, Id = (Guid?)c.Id }
            select new SourceRow { MovementId = m.Id, DocumentId = c.Id, DocumentNumber = c.Number, Type = StatementEntryType.CustomerCollection,
                OperationDate = c.OperationDate, RecordedAtUtc = m.CreatedAtUtc, Reference = c.Reference, Amount = m.Amount,
                RelatedSaleNumber = null, RelatedReceiptNumber = null, PaymentMethod = c.Method == PaymentMethod.Cash ? "Cash" : c.Method == PaymentMethod.Card ? "Card" : "Bank" };
        return sales.Concat(payments).Concat(receipts).Concat(returns).Concat(refunds).Concat(supplierPayments).Concat(purchaseReturns).Concat(supplierRefunds).Concat(openings).Concat(collections);
    }

    private sealed class SourceRow
    {
        public Guid MovementId { get; init; }
        public Guid DocumentId { get; init; }
        public string DocumentNumber { get; init; } = "";
        public StatementEntryType Type { get; init; }
        public DateOnly OperationDate { get; init; }
        public DateTimeOffset RecordedAtUtc { get; init; }
        public string? Reference { get; init; }
        public string? RelatedSaleNumber { get; init; }
        public string? RelatedReceiptNumber { get; init; }
        public string? PaymentMethod { get; init; }
        public decimal Amount { get; init; }
    }
}
