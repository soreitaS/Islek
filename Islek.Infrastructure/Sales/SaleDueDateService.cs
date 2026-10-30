using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Sales;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sales;

public sealed record ChangeSaleDueDate(DateOnly? DueDate, int ExpectedRevision, string Reason);
public sealed record DueDateHistoryEntry(Guid Id, int Revision, DateOnly? PreviousDueDate, DateOnly? DueDate,
    string Reason, Guid CreatedByUserId, string CreatedByName, DateTimeOffset CreatedAtUtc);
public sealed record SaleDueDateState(Guid SaleId, string Number, DateOnly OperationDate, DateOnly? InitialDueDate,
    DateOnly? DueDate, int Revision, List<DueDateHistoryEntry> Entries);
public sealed class SaleDueDateConflictException : Exception;
public sealed class SaleDueDateStaleException : Exception;

public sealed class SaleDueDateService(IslekDbContext db)
{
    public async Task<SaleDueDateState?> ReadAsync(Guid saleId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var sale = await db.Sales.AsNoTracking().SingleOrDefaultAsync(x => x.Id == saleId, ct);
        if (sale is null) return null;
        var entries = await db.SaleDueDateChanges.AsNoTracking().Where(x => x.SaleId == saleId).OrderByDescending(x => x.Revision)
            .Select(x => new DueDateHistoryEntry(x.Id, x.Revision, x.PreviousDueDate, x.DueDate, x.Reason, x.CreatedByUserId, x.CreatedByName, x.CreatedAtUtc)).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(sale.Id, sale.Number, sale.OperationDate, sale.DueDate, entries.Count > 0 ? entries[0].DueDate : sale.DueDate,
            entries.Count > 0 ? entries[0].Revision : 0, entries);
    }
    public async Task<(SaleDueDateChange Change, bool Replayed)> PostAsync(Guid saleId, Guid key, Guid userId, ChangeSaleDueDate input, CancellationToken ct = default)
    {
        if (saleId == Guid.Empty || key == Guid.Empty || userId == Guid.Empty || input.ExpectedRevision < 0 ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length > 500) throw new ArgumentException("Geçerli satış, sürüm ve değişiklik nedeni gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { SaleId = saleId, input.DueDate, input.ExpectedRevision, Reason = input.Reason.Trim(), UserId = userId })));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.SaleDueDateChanges.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) {
            if (existing.RequestHash != hash) throw new SaleDueDateConflictException();
            await tx.CommitAsync(ct); return (existing, true);
        }
        var sale = await db.Sales.AsNoTracking().SingleOrDefaultAsync(x => x.Id == saleId, ct) ?? throw new KeyNotFoundException();
        if (sale.PaidAtCheckout) throw new ArgumentException("Peşin satışın vadesi değiştirilemez.");
        var latest = await db.SaleDueDateChanges.AsNoTracking().Where(x => x.SaleId == saleId).OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        if ((latest?.Revision ?? 0) != input.ExpectedRevision) throw new SaleDueDateStaleException();
        var name = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
        var change = new SaleDueDateChange(key, sale, checked(input.ExpectedRevision + 1), latest is null ? sale.DueDate : latest.DueDate, input.DueDate, userId, name, input.Reason, hash);
        db.SaleDueDateChanges.Add(change); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (change, false);
    }
}
