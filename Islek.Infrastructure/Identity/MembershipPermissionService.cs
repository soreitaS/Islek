using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;
namespace Islek.Infrastructure.Identity;

public sealed class MembershipPermissionService(IslekDbContext db)
{
    public async Task<TenantMembership?> ChangeAsync(Guid id, uint version, Guid actorId, string reason, Action<TenantMembership> change, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Trim().Length > 500) throw new ArgumentException("Açıklama en fazla 500 karakter olabilir.");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, db.CurrentTenantId!.Value, ct);
        if (!await db.Memberships.AnyAsync(x => x.UserId == actorId && x.IsActive && x.Role == MembershipRole.Owner, ct)) throw new SaleAccessDeniedException();
        var m = await db.Memberships.SingleOrDefaultAsync(x => x.Id == id, ct); if (m is null) return null;
        if (m.Version != version) throw new DbUpdateConcurrencyException();
        var before = MembershipAccessChange.Snapshot(m); change(m);
        if (before != MembershipAccessChange.Snapshot(m)) {
            var name = await db.Users.Where(x => x.Id == actorId).Select(x => x.DisplayName).SingleAsync(ct);
            db.MembershipAccessChanges.Add(new(m, actorId, name, reason, before));
            db.Entry(m).Property(x => x.Version).OriginalValue = version;
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct); return m;
    }
}
