using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Finance;

public sealed record OpenFinancialAccount(string Code, string Name, FinancialAccountKind Kind, DateOnly OpeningDate, decimal OpeningBalance, string? Description);
public sealed class AccountConflictException : Exception;
public sealed class AccountCodeExistsException : Exception;
public sealed record AccountResponse(Guid Id, string Code, string Name, FinancialAccountKind Kind, string CurrencyCode,
    DateOnly OpeningDate, decimal Balance, Guid CreatedByUserId, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record AccountPage(int TotalCount, int Offset, int Limit, bool HasMore, List<AccountResponse> Entries);
public sealed record AccountMovementResponse(Guid Id, DateOnly OperationDate, string Source, decimal Amount, string Description, DateTimeOffset RecordedAt, Guid? TransferId, Guid? ExpenseId);
public sealed record AccountDetails(AccountResponse Account, List<AccountMovementResponse> Movements, int TotalCount, int Offset, int Limit, bool HasMore);

public sealed class FinancialAccountService(IslekDbContext db)
{
    public async Task<(Guid Id, bool Replayed)> OpenAsync(Guid key, Guid userId, OpenFinancialAccount input, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.Name)) throw new ArgumentException("Hesap kodu ve adı gereklidir.");
        if (key == Guid.Empty || userId == Guid.Empty) throw new ArgumentException("İşlem ve kullanıcı kimliği gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var description = string.IsNullOrWhiteSpace(input.Description) ? "Açılış bakiyesi" : input.Description.Trim();
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            Code = input.Code.Trim().ToUpperInvariant(), Name = input.Name.Trim(), input.Kind, input.OpeningDate,
            Amount = input.OpeningBalance.ToString("G29", CultureInfo.InvariantCulture), Description = description })));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) {
            if (existing.RequestHash != hash) throw new AccountConflictException();
            await transaction.CommitAsync(ct); return (existing.Id, true);
        }
        var userName = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
        var account = new FinancialAccount(key, tenant, input.Code, input.Name, input.Kind, input.OpeningDate, userId, userName, hash);
        var movement = new AccountMovement(account, input.OpeningBalance, description);
        if (await db.FinancialAccounts.AnyAsync(x => x.Code == account.Code, ct)) throw new AccountCodeExistsException();
        db.FinancialAccounts.Add(account); db.AccountMovements.Add(movement); db.AccountOutbox.Add(new(account));
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return (account.Id, false);
    }
    private IQueryable<AccountResponse> Accounts(IQueryable<FinancialAccount> accounts) => accounts.Select(x => new AccountResponse(x.Id, x.Code, x.Name, x.Kind, x.CurrencyCode,
        x.OpeningDate, db.AccountMovements.Where(m => m.AccountId == x.Id).Sum(m => (decimal?)m.Amount) ?? 0, x.CreatedByUserId, x.CreatedByName, x.CreatedAtUtc));
    public async Task<AccountPage> ListAsync(int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Sayfalama geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var count = await db.FinancialAccounts.CountAsync(ct);
        var entries = await Accounts(db.FinancialAccounts.AsNoTracking().OrderBy(x => x.Code).ThenBy(x => x.Id).Skip(offset).Take(limit)).ToListAsync(ct);
        await transaction.CommitAsync(ct); return new(count, offset, limit, (long)offset + entries.Count < count, entries);
    }
    public async Task<AccountDetails?> GetAsync(Guid id, CancellationToken ct = default, int offset = 0, int limit = 50)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var account = await Accounts(db.FinancialAccounts.AsNoTracking().Where(x => x.Id == id)).SingleOrDefaultAsync(ct); if (account is null) return null;
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Sayfalama geçersiz.");
        var count = await db.AccountMovements.CountAsync(x => x.AccountId == id, ct);
        var movements = await db.AccountMovements.AsNoTracking().Where(x => x.AccountId == id).OrderBy(x => x.OperationDate).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit)
            .Select(x => new AccountMovementResponse(x.Id, x.OperationDate, x.Source, x.Amount, x.Description, x.CreatedAtUtc, x.TransferOutId ?? x.TransferInId, x.ExpenseId)).ToListAsync(ct);
        await transaction.CommitAsync(ct); return new(account, movements, count, offset, limit, (long)offset + movements.Count < count);
    }
}
