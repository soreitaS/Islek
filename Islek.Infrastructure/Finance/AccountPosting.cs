using Islek.Domain.Finance;
using Islek.Domain.Payments;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Finance;

public sealed class AccountRequiredException : ArgumentException;
public sealed class InsufficientCashException : Exception;

internal static class AccountPosting
{
    // Caller holds the tenant posting lock and owns the document transaction.
    public static async Task<FinancialAccount> ValidateAsync(IslekDbContext db, Guid? id, PaymentMethod method, DateOnly date, decimal signedAmount, bool supplierPayment, CancellationToken ct)
    {
        if (id is null || id == Guid.Empty) throw new AccountRequiredException();
        var account = await db.FinancialAccounts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new ArgumentException("Bu işletmede geçerli bir hesap seçin.");
        var expected = method == PaymentMethod.Cash ? FinancialAccountKind.Cash
            : method == PaymentMethod.Bank || supplierPayment ? FinancialAccountKind.Bank : FinancialAccountKind.Pos;
        if (account.Kind != expected) throw new ArgumentException("Ödeme yöntemi ile hesap türü uyuşmuyor.");
        if (date < account.OpeningDate) throw new ArgumentException("İşlem tarihi hesap açılış tarihinden önce olamaz.");
        await EnsureCashBalanceAsync(db, account, date, signedAmount, ct);
        return account;
    }
    public static async Task EnsureCashBalanceAsync(IslekDbContext db, FinancialAccount account, DateOnly date, decimal signedAmount, CancellationToken ct)
    {
        if (account.Kind == FinancialAccountKind.Cash && signedAmount < 0)
        {
            var days = await db.AccountMovements.Where(x => x.AccountId == account.Id).GroupBy(x => x.OperationDate)
                .Select(g => new { Date = g.Key, Amount = g.Sum(x => x.Amount) }).ToListAsync(ct);
            var entries = days.Select(x => (x.Date, x.Amount)).Append((date, signedAmount)).GroupBy(x => x.Item1).OrderBy(x => x.Key);
            decimal balance = 0;
            foreach (var day in entries) { balance += day.Sum(x => x.Item2); if (balance < 0) throw new InsufficientCashException(); }
        }
    }
}
