using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Catalog;

public sealed record CardPreview(string[] Headers, List<ImportRow> Rows, List<string> Errors, int ValidCount, string? Token, DateTimeOffset? ExpiresAtUtc);
public sealed record CardImportPayload(Guid TenantId, Guid UserId, string Kind, string Csv, DateTimeOffset ExpiresAtUtc);
public sealed class ImportValidationException(CardPreview preview) : Exception("Dosyadaki hataları düzeltip yeniden önizleyin.") { public CardPreview Preview { get; } = preview; }
public sealed class ImportConflictException : Exception;

public sealed class CardImportService(IslekDbContext db, IDataProtectionProvider protection, TimeProvider clock)
{
    private readonly IDataProtector _protector = protection.CreateProtector("Islek.CardImport.Preview.v1");
    public async Task<CardPreview> PreviewAsync(string kind, string csv, Guid userId, CancellationToken ct = default)
    {
        var preview = await ValidateAsync(kind, csv, ct);
        if (preview.Errors.Count != 0 || preview.Rows.Any(x => x.Errors.Count != 0)) return preview;
        var expiry = clock.GetUtcNow().AddMinutes(30);
        return preview with { Token = _protector.Protect(JsonSerializer.Serialize(new CardImportPayload(db.CurrentTenantId!.Value, userId, kind, csv, expiry))), ExpiresAtUtc = expiry };
    }
    private async Task<CardPreview> ValidateAsync(string kind, string csv, CancellationToken ct)
    {
        var parsed = CardCsv.Parse(kind, csv, db.CurrentTenantId!.Value);
        var shaped = parsed.Rows.Where(x => x.Values.Length == parsed.Headers.Length).ToArray();
        var codes = shaped.Select(x => x.Values[0].ToUpperInvariant()).Distinct().ToArray();
        var existingCodes = kind == "products"
            ? await db.Products.Where(x => codes.Contains(x.Sku)).Select(x => x.Sku).ToArrayAsync(ct)
            : await db.Parties.Where(x => codes.Contains(x.Code)).Select(x => x.Code).ToArrayAsync(ct);
        foreach (var row in shaped.Where(x => existingCodes.Contains(x.Values[0].ToUpperInvariant()))) row.Errors.Add("Bu kod işletmede zaten kayıtlı.");
        if (kind == "products") {
            var barcodes = shaped.Select(x => x.Values[2]).Where(x => x.Length > 0).Distinct().ToArray();
            var existing = await db.Products.Where(x => x.Barcode != null && barcodes.Contains(x.Barcode)).Select(x => x.Barcode).ToArrayAsync(ct);
            foreach (var row in shaped.Where(x => x.Values[2].Length > 0 && existing.Contains(x.Values[2]))) row.Errors.Add("Bu barkod işletmede zaten kayıtlı.");
        }
        return new(parsed.Headers, parsed.Rows, parsed.Errors, parsed.Rows.Count(x => x.Errors.Count == 0), null, null);
    }
    public async Task<(CardImport Import, bool Replayed)> ConfirmAsync(string kind, string token, Guid key, Guid userId, CancellationToken ct = default)
    {
        if (key == Guid.Empty) throw new ArgumentException("Geçerli bir işlem anahtarı gereklidir.");
        CardImportPayload payload;
        try { payload = JsonSerializer.Deserialize<CardImportPayload>(_protector.Unprotect(token)) ?? throw new JsonException(); }
        catch (Exception ex) when (ex is CryptographicException or JsonException or ArgumentException) { throw new ArgumentException("Önizleme doğrulanamadı. Dosyayı yeniden önizleyin."); }
        if (payload.TenantId != db.CurrentTenantId || payload.UserId != userId || payload.Kind != kind || payload.Csv is null)
            throw new ArgumentException("Önizleme bu işletme, kullanıcı veya aktarım türüne ait değil.");
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kind + "\n" + payload.Csv)));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, payload.TenantId, ct);
        var existing = await db.CardImports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) {
            if (existing.RequestHash != hash || existing.CreatedByUserId != userId) throw new ImportConflictException();
            await tx.CommitAsync(ct); return (existing, true);
        }
        if (payload.ExpiresAtUtc <= clock.GetUtcNow()) throw new ArgumentException("Önizlemenin 30 dakikalık süresi doldu. Dosyayı yeniden önizleyin.");
        var preview = await ValidateAsync(kind, payload.Csv, ct);
        if (preview.Errors.Count != 0 || preview.Rows.Any(x => x.Errors.Count != 0)) throw new ImportValidationException(preview);
        foreach (var row in preview.Rows) {
            if (kind == "products") db.Products.Add(CardCsv.Product(row.Values, payload.TenantId));
            else db.Parties.Add(CardCsv.Party(row.Values, payload.TenantId));
        }
        var name = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
        var import = new CardImport(key, payload.TenantId, kind, hash, preview.Rows.Count, userId, name);
        db.CardImports.Add(import); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return (import, false);
    }
}
