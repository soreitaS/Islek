using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Finance;

public sealed record PostBusinessExpense(Guid AccountId, ExpenseCategory Category, decimal Amount, DateOnly OperationDate, string Description, string? Reference = null);
public sealed class ExpenseConflictException : Exception;
public sealed record ExpenseResponse(Guid Id, string Number, Guid AccountId, string AccountCode, string AccountName,
    string CurrencyCode, ExpenseCategory Category, decimal Amount, DateOnly OperationDate, string Description, string? Reference,
    Guid CreatedByUserId, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record ExpensePage(DateOnly? From, DateOnly? To, ExpenseCategory? Category, decimal TotalAmount, int TotalCount, int Offset, int Limit, bool HasMore, List<ExpenseResponse> Entries);

public sealed class BusinessExpenseService(IslekDbContext db)
{
    public async Task<(BusinessExpense Expense, bool Replayed)> PostAsync(Guid key, Guid userId, PostBusinessExpense input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || userId == Guid.Empty || input.AccountId == Guid.Empty || !Enum.IsDefined(input.Category) ||
            input.Amount is <= 0 or > 1000000000 || decimal.Round(input.Amount, 2) != input.Amount || string.IsNullOrWhiteSpace(input.Description))
            throw new ArgumentException("Hesap, kategori, pozitif iki ondalıklı tutar ve açıklama gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { input.AccountId, input.Category,
            Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.OperationDate, Description = input.Description.Trim(), Reference = input.Reference?.Trim() ?? "" })));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.BusinessExpenses.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) {
            if (existing.RequestHash != hash) throw new ExpenseConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var account = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.AccountId, ct) ?? throw new ArgumentException("Bu işletmede geçerli bir hesap seçin.");
        var sequence = checked((await db.BusinessExpenses.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var userName = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
        var expense = new BusinessExpense(key, tenant, userId, userName, account, input.Category, input.Amount, input.OperationDate, sequence, input.Description, input.Reference, hash);
        await AccountPosting.EnsureCashBalanceAsync(db, account, input.OperationDate, -input.Amount, ct);
        db.BusinessExpenses.Add(expense); db.AccountMovements.Add(new AccountMovement(expense)); db.ExpenseOutbox.Add(new(expense));
        await db.SaveChangesAsync(ct);
        var persisted = await db.BusinessExpenses.AsNoTracking().SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
    public static ExpenseResponse ToResponse(BusinessExpense x) => new(x.Id, x.Number, x.AccountId, x.AccountCode, x.AccountName,
        x.CurrencyCode, x.Category, x.Amount, x.OperationDate, x.Description, x.Reference, x.CreatedByUserId, x.CreatedByName, x.CreatedAtUtc);
    public async Task<ExpensePage> ReadAsync(DateOnly? from = null, DateOnly? to = null, ExpenseCategory? category = null, int offset = 0, int limit = 50, CancellationToken ct = default)
    {
        if (from > to || from < new DateOnly(2000, 1, 1) || from > new DateOnly(2100, 12, 31) || to < new DateOnly(2000, 1, 1) || to > new DateOnly(2100, 12, 31) || (category.HasValue && !Enum.IsDefined(category.Value)) || offset < 0 || limit is < 1 or > 100)
            throw new ArgumentException("Tarih, kategori veya sayfalama geçersiz.");
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var expenses = db.BusinessExpenses.AsNoTracking().Where(x => (!from.HasValue || x.OperationDate >= from.Value) && (!to.HasValue || x.OperationDate <= to.Value) && (!category.HasValue || x.Category == category.Value));
        var total = await expenses.SumAsync(x => (decimal?)x.Amount, ct) ?? 0; var count = await expenses.CountAsync(ct);
        var entries = await expenses.OrderByDescending(x => x.OperationDate).ThenByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await transaction.CommitAsync(ct); return new(from, to, category, total, count, offset, limit, (long)offset + entries.Count < count, entries.Select(ToResponse).ToList());
    }
}
