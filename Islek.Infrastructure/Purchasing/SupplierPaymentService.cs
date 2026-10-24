using Islek.Domain.Finance;
using Islek.Infrastructure.Finance;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Purchasing;

public sealed record RecordSupplierPayment(decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference = null, Guid? AccountId = null);
public sealed class SupplierPaymentConflictException : Exception;
public sealed class SupplierPaymentExceedsRemainingException : Exception;
public sealed class SupplierPaymentReceiptNotFoundException : Exception;

public sealed class SupplierPaymentService(IslekDbContext db)
{
    public async Task<(SupplierPayment Payment, bool Replayed)> PostAsync(Guid receiptId, Guid key, Guid userId, RecordSupplierPayment input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || userId == Guid.Empty || receiptId == Guid.Empty || input.Amount <= 0 || decimal.Round(input.Amount, 2) != input.Amount || !Enum.IsDefined(input.Method))
            throw new ArgumentException("Geçerli mal girişi, pozitif iki ondalıklı tutar ve tedarikçi ödemesi yöntemi gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var canonical = input.AccountId.HasValue ? JsonSerializer.Serialize(new { input.AccountId, ReceiptId = receiptId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" }) : JsonSerializer.Serialize(new { ReceiptId = receiptId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.SupplierPayments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new SupplierPaymentConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var receipt = await db.GoodsReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == receiptId, ct) ?? throw new SupplierPaymentReceiptNotFoundException();
        var settlement = await ReceiptSettlementQuery.Read(db, [receiptId]).SingleAsync(ct);
        if (input.Amount > settlement.RemainingAmount) throw new SupplierPaymentExceedsRemainingException();
        var account = await AccountPosting.ValidateAsync(db, input.AccountId, input.Method, input.OperationDate, -input.Amount, true, ct);
        var sequence = checked((await db.SupplierPayments.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var payment = new SupplierPayment(key, tenant, userId, receipt, input.Amount, input.Method, input.OperationDate, sequence, hash, input.Reference, account);
        db.SupplierPayments.Add(payment); db.PartyMovements.Add(new PartyMovement(payment)); db.SupplierPaymentOutbox.Add(new SupplierPaymentOutboxEvent(payment));
        db.AccountMovements.Add(new AccountMovement(payment));
        await db.SaveChangesAsync(ct);
        var persisted = await db.SupplierPayments.AsNoTracking().SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
}
