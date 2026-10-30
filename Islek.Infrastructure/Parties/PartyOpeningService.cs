using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;
namespace Islek.Infrastructure.Parties;

public sealed record PostPartyOpening(PartyBalanceSide Side, decimal Balance, DateOnly OperationDate, int ExpectedRevision, string Reason);
public sealed class PartyOpeningChangedException : Exception;
public sealed class PartyOpeningConflictException : Exception;
public sealed record PartyOpeningResponse(Guid Id, Guid PartyId, string Number, PartyBalanceSide Side, decimal Balance, decimal MovementAmount,
    DateOnly OperationDate, int Revision, string Reason, Guid CreatedByUserId, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record PartyOpeningState(Guid PartyId, PartyOpeningResponse? Customer, PartyOpeningResponse? Supplier,
    int TotalCount, int Offset, int Limit, bool HasMore, List<PartyOpeningResponse> Entries);

public sealed class PartyOpeningService(IslekDbContext db, TimeProvider clock)
{
    public static PartyOpeningResponse Response(PartyOpeningBalance x) => new(x.Id, x.PartyId, x.Number, x.Side, x.Balance, x.MovementAmount,
        x.OperationDate, x.Revision, x.Reason, x.CreatedByUserId, x.CreatedByName, x.CreatedAtUtc);
    public async Task<PartyOpeningState?> ReadAsync(Guid partyId, int offset = 0, int limit = 25, CancellationToken ct = default)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Sayfalama geçersiz.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == partyId, ct); if (party is null) return null;
        if (party.IsGeneralCustomer) throw new ArgumentException("Genel Müşteri için devir kaydedilemez.");
        var query = db.PartyOpeningBalances.AsNoTracking().Where(x => x.PartyId == partyId);
        var customer = await query.Where(x => x.Side == PartyBalanceSide.Customer).OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        var supplier = await query.Where(x => x.Side == PartyBalanceSide.Supplier).OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        var count = await query.CountAsync(ct); var entries = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct); return new(partyId, customer is null ? null : Response(customer), supplier is null ? null : Response(supplier), count, offset, limit, (long)offset + entries.Count < count, entries.Select(Response).ToList());
    }
    public async Task<(PartyOpeningBalance Entry, bool Replayed)?> PostAsync(Guid partyId, Guid key, Guid actor, PostPartyOpening input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || actor == Guid.Empty || input.ExpectedRevision < 0 || !Enum.IsDefined(input.Side)) throw new ArgumentException("Geçerli işlem, devir türü ve sürüm gereklidir.");
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { partyId, input.Side,
            Balance = input.Balance.ToString("G29", CultureInfo.InvariantCulture), input.OperationDate, input.ExpectedRevision, Reason = input.Reason?.Trim() })));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, db.CurrentTenantId!.Value, ct);
        if (!await db.Memberships.AnyAsync(x => x.UserId == actor && x.IsActive && x.Role == MembershipRole.Owner, ct)) throw new SaleAccessDeniedException();
        var existing = await db.PartyOpeningBalances.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) { if (existing.RequestHash != hash) throw new PartyOpeningConflictException(); await tx.CommitAsync(ct); return (existing, true); }
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == partyId, ct); if (party is null) return null;
        var previous = await db.PartyOpeningBalances.AsNoTracking().Where(x => x.PartyId == partyId && x.Side == input.Side).OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        if ((previous?.Revision ?? 0) != input.ExpectedRevision) throw new PartyOpeningChangedException();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul")).DateTime);
        if (input.OperationDate > today) throw new ArgumentException("Devir tarihi gelecekte olamaz.");
        if (previous is not null && previous.OperationDate != input.OperationDate) throw new ArgumentException("Düzeltmede ilk devir tarihi korunmalıdır.");
        if (previous is null) {
            var dates = input.Side == PartyBalanceSide.Customer
                ? db.Sales.Where(x => x.CustomerId == partyId).Select(x => (DateOnly?)x.OperationDate)
                    .Concat(db.SalePayments.Where(x => x.CustomerId == partyId).Select(x => (DateOnly?)x.OperationDate))
                    .Concat(db.SaleReturns.Where(x => x.CustomerId == partyId).Select(x => (DateOnly?)x.OperationDate))
                    .Concat(db.SaleRefunds.Where(x => x.CustomerId == partyId).Select(x => (DateOnly?)x.OperationDate))
                : db.GoodsReceipts.Where(x => x.SupplierId == partyId).Select(x => (DateOnly?)x.OperationDate)
                    .Concat(db.SupplierPayments.Where(x => x.SupplierId == partyId).Select(x => (DateOnly?)x.OperationDate))
                    .Concat(db.PurchaseReturns.Where(x => x.SupplierId == partyId).Select(x => (DateOnly?)x.OperationDate))
                    .Concat(db.SupplierRefunds.Where(x => x.SupplierId == partyId).Select(x => (DateOnly?)x.OperationDate));
            var first = await dates.MinAsync(ct);
            if (first.HasValue && input.OperationDate > first) throw new ArgumentException("Devir tarihi bu roldeki ilk kayıtlı işlemden sonra olamaz.");
        }
        if (input.Side == PartyBalanceSide.Customer && previous is not null) {
            var anchor = await db.PartyOpeningBalances.Where(x => x.PartyId == partyId && x.Side == input.Side && x.Revision == 1).Select(x => x.Id).SingleAsync(ct);
            var collected = await db.CollectionAllocations.Where(x => x.OpeningBalanceId == anchor).SumAsync(x => (decimal?)x.Amount,ct) ?? 0;
            if (collected > 0 && input.Balance < collected) throw new ArgumentException("Devir, bu kaleme tahsil edilmiş toplamın altına indirilemez.");
        }
        var sequence = checked((await db.PartyOpeningBalances.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var name = await db.Users.Where(x => x.Id == actor).Select(x => x.DisplayName).SingleAsync(ct);
        var entry = new PartyOpeningBalance(key, party, input.Side, input.Balance, previous?.Balance ?? 0, input.OperationDate,
            checked((previous?.Revision ?? 0) + 1), sequence, input.Reason!, hash, actor, name);
        db.PartyOpeningBalances.Add(entry); db.PartyMovements.Add(new PartyMovement(entry)); db.PartyOpeningOutbox.Add(new(entry));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return (entry, false);
    }
}
