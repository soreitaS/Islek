using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sharing;

public sealed class SaleShareConflictException : Exception;
public sealed class ShareSaleNotFoundException : Exception;
public sealed record SharedSale(CustomerSaleSummary Summary, DateTimeOffset ExpiresAtUtc);

public sealed class SaleShareService(IslekDbContext db, SaleShareTokens tokens, TimeProvider clock)
{
    public async Task<(SaleShareLink Link, bool Replayed)> CreateAsync(Guid saleId, Guid key, Guid userId, int days, CancellationToken ct = default, bool requireReceivable = false)
    {
        if (key == Guid.Empty || saleId == Guid.Empty || userId == Guid.Empty || days is not (1 or 7 or 30)) throw new ArgumentException("Geçerli satış ve 1, 7 veya 30 gün geçerlilik seçin.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme gereklidir.");
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { SaleId = saleId, Days = days })));
        if (requireReceivable) hash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(hash + ":reminder")));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.Set<SaleShareLink>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) {
            if (existing.RequestHash != hash) throw new SaleShareConflictException();
            if (requireReceivable) {
                var current = await new CustomerSaleSummaryQuery(db).ReadWithinPostingTransactionAsync(saleId, ct) ?? throw new ShareSaleNotFoundException();
                if (current.RemainingAmount <= 0) throw new NoOpenReceivableException();
                var original = JsonSerializer.Deserialize<CustomerSaleSummary>(existing.SnapshotJson, SaleShareTokens.JsonOptions)!;
                if (current.RemainingAmount != original.RemainingAmount || current.DueDate != original.DueDate ||
                    current.CustomerName != original.CustomerName || current.BusinessName != original.BusinessName)
                    throw new ReminderChangedException();
            }
            await transaction.CommitAsync(ct); return (existing, true);
        }
        // Financial postings use this same lock; their totals cannot change between these reads.
        var snapshot = await new CustomerSaleSummaryQuery(db).ReadWithinPostingTransactionAsync(saleId, ct) ?? throw new ShareSaleNotFoundException();
        if (requireReceivable && snapshot.RemainingAmount <= 0) throw new NoOpenReceivableException();
        var name = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
        var token = tokens.Create(tenant, key);
        var link = new SaleShareLink(key, tenant, saleId, userId, name, clock.GetUtcNow().AddDays(days), SaleShareTokens.Hash(token), tokens.Store(token), JsonSerializer.Serialize(snapshot, SaleShareTokens.JsonOptions), hash);
        db.Set<SaleShareLink>().Add(link); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return (link, false);
    }
    public async Task<bool> RevokeAsync(Guid saleId, Guid id, CancellationToken ct = default)
    {
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme gereklidir.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var link = await db.Set<SaleShareLink>().SingleOrDefaultAsync(x => x.Id == id && x.SaleId == saleId, ct);
        if (link is null) return false;
        link.Revoke(clock.GetUtcNow()); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return true;
    }
}

// Anonymous requests get a separate context, scoped solely by an authenticated token; RLS stays active.
public sealed class PublicSaleShareReader(DbContextOptions<IslekDbContext> options, SaleShareTokens tokens, TimeProvider clock)
{
    private sealed record SharedTenant(Guid? TenantId) : ITenantContext;
    public async Task<SharedSale?> ReadAsync(string token, CancellationToken ct = default)
    {
        var identity = tokens.Read(token); if (identity is null) return null;
        await using var db = new IslekDbContext(options, new SharedTenant(identity.Value.Tenant));
        var row = await db.Set<SaleShareLink>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == identity.Value.Id, ct);
        if (row is null || row.RevokedAtUtc is not null || row.ExpiresAtUtc <= clock.GetUtcNow() || !SaleShareTokens.Matches(token, row.TokenHash)) return null;
        try { var summary = JsonSerializer.Deserialize<CustomerSaleSummary>(row.SnapshotJson, SaleShareTokens.JsonOptions); return summary is null ? null : new(summary, row.ExpiresAtUtc); }
        catch (JsonException) { return null; }
    }
}
