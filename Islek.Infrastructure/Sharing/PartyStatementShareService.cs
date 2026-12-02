using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sharing;

public sealed class PartyStatementShareConflictException : Exception;

public sealed class PartyStatementShareService(IslekDbContext db, PartyStatementShareTokens tokens, TimeProvider clock)
{
    public Task<bool> CanShareAsync(Guid partyId, CancellationToken ct) =>
        db.Parties.AnyAsync(p => p.Id == partyId && !p.IsGeneralCustomer, ct);

    public async Task<(PartyStatementShareLink Link, string? Token)?> CreateAsync(Guid partyId, Guid key, Guid actorId,
        DateOnly from, DateOnly to, int days, CancellationToken ct)
    {
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme gereklidir.");
        if (key == Guid.Empty || actorId == Guid.Empty || from == DateOnly.MinValue || from > to || days is not (1 or 7 or 30))
            throw new ArgumentException("Geçerli bir tarih aralığı ve 1, 7 veya 30 gün geçerlilik seçin.");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await CanShareAsync(partyId, ct)) return null;

        // Serialize retries of this command without locking unrelated shares or financial postings.
        var lockKey = $"statement-share:{tenant:N}:{key:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        var existing = await db.PartyStatementShareLinks.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.PartyId != partyId || existing.CreatedByUserId != actorId || existing.From != from ||
                existing.To != to || existing.ValidForDays != days)
                throw new PartyStatementShareConflictException();
            await transaction.CommitAsync(ct);
            return (existing, null);
        }

        var now = clock.GetUtcNow();
        if (to > StatementShareTime.TurkeyDate(now))
            throw new ArgumentException("Bitiş tarihi Türkiye gününden sonra olamaz.");
        if (!PublicStatementLimits.IncludesPeriod(from, to))
            throw new PublicStatementLimitException($"Ekstre dönemi en fazla {PublicStatementLimits.MaxDays} takvim günü olabilir.");
        await new PartyStatementQuery(db).CheckPublicMovementLimitAsync(partyId, from, to, ct);
        var token = tokens.Create(tenant, key);
        var link = new PartyStatementShareLink(key, tenant, partyId, actorId, from, to, days, now, PartyStatementShareTokens.Hash(token));
        db.PartyStatementShareLinks.Add(link);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (link, token);
    }

    public async Task<bool> RevokeAsync(Guid partyId, Guid linkId, CancellationToken ct)
    {
        var links = db.PartyStatementShareLinks.Where(x => x.Id == linkId && x.PartyId == partyId);
        var now = clock.GetUtcNow();
        var changed = await links.Where(x => x.RevokedAtUtc == null).ExecuteUpdateAsync(setters => setters
            .SetProperty(x => x.RevokedAtUtc, now).SetProperty(x => x.UpdatedAtUtc, now), ct);
        return changed > 0 || await links.AnyAsync(ct);
    }
}

public sealed record PartyStatementShareScope(Guid TenantId, Guid PartyId, DateOnly From, DateOnly To, DateTimeOffset ExpiresAtUtc);

public sealed record PartyStatementShareResolution(PartyStatementShareScope? Scope, string Outcome);

internal static class StatementShareTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public static DateOnly TurkeyDate(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Zone).DateTime);
}

public sealed class PublicPartyStatementShareReader(DbContextOptions<IslekDbContext> options, PartyStatementShareTokens tokens, TimeProvider clock)
{
    private sealed record SharedTenant(Guid? TenantId) : ITenantContext;

    public async Task<PublicPartyStatement?> ReadStatementAsync(PartyStatementShareScope scope, int page, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var db = new IslekDbContext(options, new SharedTenant(scope.TenantId));
        return await new PartyStatementQuery(db).ReadPublicAsync(scope.PartyId, scope.From, scope.To,
            StatementShareTime.TurkeyDate(now), now, scope.ExpiresAtUtc, page, ct);
    }

    public async Task<PartyStatementShareScope?> ResolveAsync(string token, CancellationToken ct = default) =>
        (await ResolveWithOutcomeAsync(token, clientIp: null, ct)).Scope;

    public async Task<PartyStatementShareResolution> ResolveWithOutcomeAsync(string token, string? clientIp, CancellationToken ct = default)
    {
        if (tokens.Read(token) is not { } identity)
            return new(null, "InvalidToken");
        await using var db = new IslekDbContext(options, new SharedTenant(identity.TenantId));
        var link = await db.PartyStatementShareLinks.AsNoTracking().SingleOrDefaultAsync(x => x.Id == identity.LinkId, ct);
        if (link is null)
            return new(null, "NotFound");

        var now = clock.GetUtcNow();
        var outcome = !PartyStatementShareTokens.Matches(token, link.TokenHash) ? "Rejected"
            : link.RevokedAtUtc is not null ? "Revoked"
            : link.ExpiresAtUtc <= now ? "Expired"
            : "Granted";

        db.PartyStatementShareAccessLogs.Add(new PartyStatementShareAccessLog(
            Guid.NewGuid(), link.TenantId, link.Id, now, outcome, clientIp));
        await db.SaveChangesAsync(ct);

        return outcome == "Granted"
            ? new(new PartyStatementShareScope(link.TenantId, link.PartyId, link.From, link.To, link.ExpiresAtUtc), outcome)
            : new(null, outcome);
    }
}
