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
        var all = sales.Concat(payments).Concat(receipts).Concat(returns).Concat(refunds).Concat(supplierPayments).Concat(purchaseReturns).Concat(supplierRefunds).Concat(openings).Concat(collections);
        var opening = from.HasValue ? await all.Where(x => x.OperationDate < from.Value).SumAsync(x => (decimal?)x.Amount, ct) ?? 0 : 0;
        var period = all;
        if (from.HasValue) period = period.Where(x => x.OperationDate >= from.Value);
        if (to.HasValue) period = period.Where(x => x.OperationDate <= to.Value);
        var totals = await period.GroupBy(x => 1).Select(g => new
        {
            Count = g.Count(), Debit = g.Sum(x => x.Amount > 0 ? x.Amount : 0), Credit = g.Sum(x => x.Amount < 0 ? -x.Amount : 0)
        }).SingleOrDefaultAsync(ct);
        var ordered = period.OrderBy(x => x.OperationDate).ThenBy(x => x.Type == StatementEntryType.OpeningBalance ? 0 : 1).ThenBy(x => x.RecordedAtUtc).ThenBy(x => x.MovementId);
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
