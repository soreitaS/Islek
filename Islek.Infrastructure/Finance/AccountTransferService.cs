using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Finance;

public sealed record PostAccountTransfer(Guid SourceAccountId, Guid TargetAccountId, decimal Amount, DateOnly OperationDate, string? Description = null, decimal CommissionAmount = 0);
public sealed class TransferConflictException : Exception;
public sealed class InsufficientTransferBalanceException : Exception;

public sealed class AccountTransferService(IslekDbContext db)
{
    public async Task<(AccountTransfer Transfer, bool Replayed)> PostAsync(Guid key, Guid userId, PostAccountTransfer input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || userId == Guid.Empty || input.SourceAccountId == Guid.Empty || input.TargetAccountId == Guid.Empty || input.SourceAccountId == input.TargetAccountId ||
            input.Amount is <= 0 or > 1000000000 || decimal.Round(input.Amount, 2) != input.Amount)
            throw new ArgumentException("İki farklı hesap ve pozitif, en fazla iki ondalıklı transfer tutarı girin.");
        if (input.CommissionAmount < 0 || input.CommissionAmount >= input.Amount || decimal.Round(input.CommissionAmount, 2) != input.CommissionAmount)
            throw new ArgumentException("Komisyon sıfır veya pozitif, iki ondalıklı ve transfer tutarından küçük olmalıdır.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var description = string.IsNullOrWhiteSpace(input.Description) ? "Hesaplar arası transfer" : input.Description.Trim();
        // Preserve the original fingerprint for zero-commission transfers, including pending requests from before this feature.
        var canonical = input.CommissionAmount == 0
            ? JsonSerializer.SerializeToUtf8Bytes(new { input.SourceAccountId, input.TargetAccountId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.OperationDate, Description = description })
            : JsonSerializer.SerializeToUtf8Bytes(new { input.SourceAccountId, input.TargetAccountId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.OperationDate, Description = description, CommissionAmount = input.CommissionAmount.ToString("G29", CultureInfo.InvariantCulture) });
        var hash = Convert.ToHexString(SHA256.HashData(canonical));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.AccountTransfers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null) {
            if (existing.RequestHash != hash) throw new TransferConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var source = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.SourceAccountId, ct);
        var target = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.TargetAccountId, ct);
        if (source is null || target is null) throw new ArgumentException("Bu işletmede geçerli iki hesap seçin.");
        var sequence = checked((await db.AccountTransfers.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var userName = await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct);
        var transfer = new AccountTransfer(key, tenant, userId, userName, source, target, input.Amount, input.OperationDate, sequence, description, hash, input.CommissionAmount);
        var available = await db.AccountMovements.Where(x => x.AccountId == source.Id && x.OperationDate <= input.OperationDate).SumAsync(x => (decimal?)x.Amount, ct) ?? 0;
        if (available < input.Amount) throw new InsufficientTransferBalanceException();
        await AccountPosting.EnsureCashBalanceAsync(db, source, input.OperationDate, -input.Amount, ct);
        db.AccountTransfers.Add(transfer); db.AccountMovements.AddRange(new AccountMovement(transfer, true), new AccountMovement(transfer, false)); db.TransferOutbox.Add(new(transfer));
        if (transfer.CommissionAmount > 0) db.PosCommissionExpenses.Add(new(transfer));
        await db.SaveChangesAsync(ct);
        var persisted = await db.AccountTransfers.AsNoTracking().SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
}
