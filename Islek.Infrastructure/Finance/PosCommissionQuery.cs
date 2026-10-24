using System.Data;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Finance;

public sealed record PosCommissionEntry(Guid Id, Guid TransferId, string TransferNumber, DateOnly OperationDate,
    string SourceCode, string SourceName, string TargetCode, string TargetName, decimal TransferAmount, decimal NetAmount,
    decimal Amount, string Description, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record PosCommissionPage(DateOnly? From, DateOnly? To, decimal TotalAmount, int TotalCount, int Offset, int Limit, bool HasMore, List<PosCommissionEntry> Entries);

public sealed class PosCommissionQuery(IslekDbContext db)
{
    public async Task<PosCommissionPage> ReadAsync(DateOnly? from = null, DateOnly? to = null, int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (from > to || from < new DateOnly(2000, 1, 1) || from > new DateOnly(2100, 12, 31) || to < new DateOnly(2000, 1, 1) || to > new DateOnly(2100, 12, 31) || offset < 0 || limit is < 1 or > 100)
            throw new ArgumentException("Tarih aralığı veya sayfalama geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var expenses = db.PosCommissionExpenses.AsNoTracking().Where(x => (!from.HasValue || x.OperationDate >= from.Value) && (!to.HasValue || x.OperationDate <= to.Value));
        var total = await expenses.SumAsync(x => (decimal?)x.Amount, ct) ?? 0; var count = await expenses.CountAsync(ct);
        var entries = await expenses.OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit)
            .Join(db.AccountTransfers.AsNoTracking(), e => new { e.TenantId, Id = e.TransferId }, t => new { t.TenantId, t.Id },
                (e, t) => new PosCommissionEntry(e.Id, t.Id, t.Number, e.OperationDate, t.SourceCode, t.SourceName, t.TargetCode, t.TargetName,
                    t.Amount, t.Amount - t.CommissionAmount, e.Amount, t.Description, t.CreatedByName, e.CreatedAtUtc)).ToListAsync(ct);
        await transaction.CommitAsync(ct); return new(from, to, total, count, offset, limit, (long)offset + entries.Count < count, entries);
    }
}
