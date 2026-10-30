using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Finance;

public sealed record PostCashCount(DateOnly OperationDate, decimal CountedAmount, string? Reason, string MovementRevision, int ExpectedCountRevision);
public sealed class CashCountChangedException : Exception;
public sealed class CashCountConflictException : Exception;
public sealed record CashActorActivity(Guid UserId, string Name, decimal Inflow, decimal Outflow);
public sealed record CashCountResponse(Guid Id, Guid AccountId, DateOnly OperationDate, int Revision, decimal ExpectedAmount,
    decimal CountedAmount, decimal Difference, string? Reason, Guid CreatedByUserId, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record CashCountPreview(Guid AccountId, string Code, string Name, DateOnly Date, DateOnly Today, decimal OpeningBalance,
    decimal Inflow, decimal Outflow, decimal ExpectedAmount, string MovementRevision, int CountRevision,
    CashCountResponse? LatestCount, bool NeedsReview, List<CashActorActivity> Activity);
public sealed record CashCountHistory(int TotalCount, int Offset, int Limit, bool HasMore, List<CashCountResponse> Entries);

public sealed class CashCountService(IslekDbContext db, TimeProvider clock)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), Zone).DateTime);
    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    private static string Amount(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
    public static CashCountResponse Response(CashCount x) => new(x.Id, x.AccountId, x.OperationDate, x.Revision, x.ExpectedAmount,
        x.CountedAmount, x.Difference, x.Reason, x.CreatedByUserId, x.CreatedByName, x.CreatedAtUtc);

    private async Task<FinancialAccount?> Account(Guid id, DateOnly date, CancellationToken ct)
    {
        if (date < new DateOnly(2000, 1, 1) || date > Today) throw new ArgumentException("Sayım tarihi bugün veya geçmişte olmalıdır.");
        var account = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (account is null) return null;
        if (account.Kind != FinancialAccountKind.Cash) throw new ArgumentException("Yalnız nakit kasa hesabı sayılabilir.");
        if (date < account.OpeningDate) throw new ArgumentException("Sayım tarihi hesap açılışından önce olamaz.");
        return account;
    }
    // The ledger is append-only. Including its count detects even zero-net late postings.
    private async Task<(string Revision, decimal Opening, decimal Inflow, decimal Outflow)> Ledger(Guid account, DateOnly date, CancellationToken ct)
    {
        var totals = await db.AccountMovements.AsNoTracking().Where(x => x.AccountId == account && x.OperationDate <= date)
            .GroupBy(x => 1).Select(g => new {
                Count = g.LongCount(), Opening = g.Sum(x => x.OperationDate < date ? x.Amount : 0),
                Inflow = g.Sum(x => x.OperationDate == date && x.Amount > 0 ? x.Amount : 0),
                Outflow = -g.Sum(x => x.OperationDate == date && x.Amount < 0 ? x.Amount : 0)
            }).SingleOrDefaultAsync(ct);
        var opening = totals?.Opening ?? 0; var inflow = totals?.Inflow ?? 0; var outflow = totals?.Outflow ?? 0;
        var revision = Hash(new { account, date, Count = totals?.Count ?? 0, Opening = Amount(opening), Inflow = Amount(inflow), Outflow = Amount(outflow) });
        return (revision, opening, inflow, outflow);
    }
    public async Task<CashCountPreview?> PreviewAsync(Guid accountId, DateOnly date, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var account = await Account(accountId, date, ct); if (account is null) return null;
        var ledger = await Ledger(accountId, date, ct);
        var last = await db.CashCounts.AsNoTracking().Where(x => x.AccountId == accountId && x.OperationDate == date).OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        var activity = await Activity(account, date, ct);
        await tx.CommitAsync(ct);
        return new(account.Id, account.Code, account.Name, date, Today, ledger.Opening, ledger.Inflow, ledger.Outflow,
            ledger.Opening + ledger.Inflow - ledger.Outflow, ledger.Revision, last?.Revision ?? 0, last is null ? null : Response(last),
            last is not null && last.MovementRevision != ledger.Revision, activity);
    }
    public async Task<(CashCount Count, bool Replayed)?> PostAsync(Guid accountId, Guid key, Guid actorId, PostCashCount input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || actorId == Guid.Empty || input.ExpectedCountRevision < 0 || input.MovementRevision?.Length != 64)
            throw new ArgumentException("Geçerli işlem ve önizleme sürümü gereklidir.");
        var hash = Hash(new { accountId, input.OperationDate, Counted = Amount(input.CountedAmount), Reason = input.Reason?.Trim() ?? "",
            input.MovementRevision, input.ExpectedCountRevision });
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, db.CurrentTenantId!.Value, ct);
        if (!await db.Memberships.AnyAsync(x => x.UserId == actorId && x.IsActive && x.Role == MembershipRole.Owner, ct)) throw new SaleAccessDeniedException();
        var existing = await db.CashCounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) {
            if (existing.RequestHash != hash) throw new CashCountConflictException();
            await tx.CommitAsync(ct); return (existing, true);
        }
        var account = await Account(accountId, input.OperationDate, ct); if (account is null) return null;
        var ledger = await Ledger(accountId, input.OperationDate, ct);
        var revision = await db.CashCounts.Where(x => x.AccountId == accountId && x.OperationDate == input.OperationDate).MaxAsync(x => (int?)x.Revision, ct) ?? 0;
        if (ledger.Revision != input.MovementRevision || revision != input.ExpectedCountRevision) throw new CashCountChangedException();
        var name = await db.Users.Where(x => x.Id == actorId).Select(x => x.DisplayName).SingleAsync(ct);
        var count = new CashCount(key, account, input.OperationDate, checked(revision + 1), ledger.Opening + ledger.Inflow - ledger.Outflow,
            input.CountedAmount, input.Reason, ledger.Revision, hash, actorId, name);
        db.CashCounts.Add(count); db.CashCountOutbox.Add(new(count));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return (count, false);
    }
    public async Task<CashCountHistory?> HistoryAsync(Guid accountId, int offset = 0, int limit = 25, CancellationToken ct = default)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Sayfalama geçersiz.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var account = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == accountId, ct);
        if (account is null) return null;
        if (account.Kind != FinancialAccountKind.Cash) throw new ArgumentException("Yalnız nakit kasa hesabı sayılabilir.");
        var query = db.CashCounts.AsNoTracking().Where(x => x.AccountId == accountId);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.Revision).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct); return new(total, offset, limit, (long)offset + rows.Count < total, rows.Select(Response).ToList());
    }
    private async Task<List<CashActorActivity>> Activity(FinancialAccount account, DateOnly date, CancellationToken ct)
    {
        var rows = await db.AccountMovements.AsNoTracking().Where(x => x.AccountId == account.Id && x.OperationDate == date)
            .Select(m => new {
                m.Amount,
                Actor = m.Source == "Opening" ? account.CreatedByUserId :
                    db.CustomerCollections.Where(x => x.Id == m.CollectionId).Select(x => (Guid?)x.CreatedByUserId).FirstOrDefault() ??
                    db.SalePayments.Where(x => x.Id == m.PaymentId).Select(x => (Guid?)x.CreatedByUserId).FirstOrDefault() ??
                    db.SaleRefunds.Where(x => x.Id == m.RefundId).Select(x => (Guid?)x.CreatedByUserId).FirstOrDefault() ??
                    db.SupplierPayments.Where(x => x.Id == m.SupplierPaymentId).Select(x => (Guid?)x.CreatedByUserId).FirstOrDefault() ??
                    db.SupplierRefunds.Where(x => x.Id == m.SupplierRefundId).Select(x => (Guid?)x.CreatedByUserId).FirstOrDefault() ??
                    db.AccountTransfers.Where(x => x.Id == (m.TransferOutId ?? m.TransferInId)).Select(x => (Guid?)x.CreatedByUserId).FirstOrDefault() ??
                    db.BusinessExpenses.Where(x => x.Id == m.ExpenseId).Select(x => (Guid?)x.CreatedByUserId).FirstOrDefault()
            }).ToListAsync(ct);
        var ids = rows.Where(x => x.Actor.HasValue).Select(x => x.Actor!.Value).Distinct().ToArray();
        var names = await db.Users.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
        return rows.GroupBy(x => x.Actor).Select(g => new CashActorActivity(g.Key ?? Guid.Empty,
            g.Key.HasValue ? names.GetValueOrDefault(g.Key.Value, "Kullanıcı") : "Diğer hareketler", g.Where(x => x.Amount > 0).Sum(x => x.Amount), -g.Where(x => x.Amount < 0).Sum(x => x.Amount)))
            .OrderBy(x => x.Name).ThenBy(x => x.UserId).ToList();
    }
}
