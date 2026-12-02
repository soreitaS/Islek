using System.Data;
using Islek.Domain.Payments;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Reports;

public enum DailyMoneyDirection { Collections, Outflows }
public sealed record DailyMoneyMovement(Guid Id, string Source, string Number, DateOnly OperationDate,
    string? PartyName, string? AccountCode, PaymentMethod? Method, decimal Amount);
public sealed record DailyMoneyMovements(DateOnly Date, DailyMoneyDirection Kind, decimal TotalAmount, int TotalCount,
    int Offset, int Limit, bool HasMore, List<DailyMoneyMovement> Entries);

public sealed class DailyMoneyMovementQuery(IslekDbContext db)
{
    public async Task<DailyMoneyMovements> ReadAsync(DateOnly date, DailyMoneyDirection kind,
        int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (date < new DateOnly(2000, 1, 1) || date > new DateOnly(2100, 12, 31) ||
            !Enum.IsDefined(kind) || offset < 0 || limit is < 1 or > 100)
            throw new ArgumentException("Tarih, hareket türü veya sayfalama geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var query = (kind == DailyMoneyDirection.Collections ? Collections() : Outflows()).Where(x => x.OperationDate == date);
        var totals = await query.GroupBy(x => 1).Select(g => new { Count = g.Count(), Amount = g.Sum(x => x.Amount) }).SingleOrDefaultAsync(ct);
        var rows = await query.OrderByDescending(x => x.RecordedAtUtc).ThenBy(x => x.Source).ThenBy(x => x.Id)
            .Skip(offset).Take(limit).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new(date, kind, totals?.Amount ?? 0, totals?.Count ?? 0, offset, limit,
            (long)offset + rows.Count < (totals?.Count ?? 0),
            rows.Select(x => new DailyMoneyMovement(x.Id, x.Source, x.Number, x.OperationDate,
                x.PartyName, x.AccountCode, x.Method, x.Amount)).ToList());
    }

    private IQueryable<Row> Collections()
    {
        var payments = db.SalePayments.AsNoTracking().Where(x => x.CollectionId == null).Select(x => new Row
        {
            Id = x.Id, Source = "SalePayment", Number = x.Number, OperationDate = x.OperationDate,
            RecordedAtUtc = x.CreatedAtUtc, PartyName = x.CustomerName, AccountCode = x.AccountCode, Method = x.Method, Amount = x.Amount
        });
        var collections = db.CustomerCollections.AsNoTracking().Select(x => new Row
        {
            Id = x.Id, Source = "CustomerCollection", Number = x.Number, OperationDate = x.OperationDate,
            RecordedAtUtc = x.CreatedAtUtc, PartyName = x.CustomerName, AccountCode = x.AccountCode, Method = x.Method, Amount = x.Amount
        });
        return payments.Concat(collections);
    }

    private IQueryable<Row> Outflows()
    {
        var refunds = db.SaleRefunds.AsNoTracking().Select(x => new Row
        {
            Id = x.Id, Source = "SaleRefund", Number = x.Number, OperationDate = x.OperationDate,
            RecordedAtUtc = x.CreatedAtUtc, PartyName = x.CustomerName, AccountCode = x.AccountCode, Method = x.Method, Amount = x.Amount
        });
        var payments = db.SupplierPayments.AsNoTracking().Select(x => new Row
        {
            Id = x.Id, Source = "SupplierPayment", Number = x.Number, OperationDate = x.OperationDate,
            RecordedAtUtc = x.CreatedAtUtc, PartyName = x.SupplierName, AccountCode = x.AccountCode, Method = x.Method, Amount = x.Amount
        });
        var expenses = db.BusinessExpenses.AsNoTracking().Select(x => new Row
        {
            Id = x.Id, Source = "BusinessExpense", Number = x.Number, OperationDate = x.OperationDate,
            RecordedAtUtc = x.CreatedAtUtc, PartyName = null, AccountCode = x.AccountCode, Method = null, Amount = x.Amount
        });
        var commissions = from expense in db.PosCommissionExpenses.AsNoTracking()
                          join transfer in db.AccountTransfers on new { expense.TenantId, Id = expense.TransferId }
                              equals new { transfer.TenantId, transfer.Id }
                          select new Row
                          {
                              Id = expense.Id, Source = "PosCommission", Number = transfer.Number, OperationDate = expense.OperationDate,
                              RecordedAtUtc = expense.CreatedAtUtc, PartyName = null,
                              AccountCode = transfer.SourceCode + " → " + transfer.TargetCode, Method = null, Amount = expense.Amount
                          };
        return refunds.Concat(payments).Concat(expenses).Concat(commissions);
    }

    private sealed class Row
    {
        public Guid Id { get; init; }
        public string Source { get; init; } = "";
        public string Number { get; init; } = "";
        public DateOnly OperationDate { get; init; }
        public DateTimeOffset RecordedAtUtc { get; init; }
        public string? PartyName { get; init; }
        public string? AccountCode { get; init; }
        public PaymentMethod? Method { get; init; }
        public decimal Amount { get; init; }
    }
}
