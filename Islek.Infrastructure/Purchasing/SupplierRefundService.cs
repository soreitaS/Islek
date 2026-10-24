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

public sealed record RecordSupplierRefund(decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference = null, Guid? AccountId = null);
public sealed class SupplierRefundConflictException : Exception;
public sealed class SupplierRefundExceedsDueException : Exception;
public sealed class SupplierRefundReceiptNotFoundException : Exception;

public sealed class SupplierRefundService(IslekDbContext db)
{
    public async Task<(SupplierRefund Refund, bool Replayed)> PostAsync(Guid receiptId, Guid key, Guid userId, RecordSupplierRefund input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || userId == Guid.Empty || receiptId == Guid.Empty || input.Amount <= 0 || decimal.Round(input.Amount, 2) != input.Amount || input.Method is not (PaymentMethod.Cash or PaymentMethod.Bank))
            throw new ArgumentException("Geçerli mal girişi, pozitif iki ondalıklı tutar ve nakit/banka yöntemi gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var canonical = input.AccountId.HasValue ? JsonSerializer.Serialize(new { input.AccountId, ReceiptId = receiptId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" }) : JsonSerializer.Serialize(new { ReceiptId = receiptId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var existing = await db.SupplierRefunds.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new SupplierRefundConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var receipt = await db.GoodsReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == receiptId, ct) ?? throw new SupplierRefundReceiptNotFoundException();
        var settlement = await ReceiptSettlementQuery.Read(db, [receiptId]).SingleAsync(ct);
        if (input.Amount > settlement.RefundDueAmount) throw new SupplierRefundExceedsDueException();
        var minimumDate = await MinimumDateAsync(db, receiptId, receipt.OperationDate, ct);
        if (input.OperationDate < minimumDate) throw new ArgumentException($"Tedarikçiden para iadesi tarihi kaynak tedarikçi ödemesi/ürün iadesi tarihlerinden önce olamaz ({minimumDate:yyyy-MM-dd}).");
        var account = await AccountPosting.ValidateAsync(db, input.AccountId, input.Method, input.OperationDate, input.Amount, false, ct);
        var sequence = checked((await db.SupplierRefunds.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var refund = new SupplierRefund(key, tenant, userId, receipt, input.Amount, input.Method, input.OperationDate, sequence, hash, input.Reference, account, await db.Users.Where(x => x.Id == userId).Select(x => x.DisplayName).SingleAsync(ct));
        db.SupplierRefunds.Add(refund); db.PartyMovements.Add(new PartyMovement(refund)); db.SupplierRefundOutbox.Add(new SupplierRefundOutboxEvent(refund));
        db.AccountMovements.Add(new AccountMovement(refund));
        await db.SaveChangesAsync(ct);
        var persisted = await db.SupplierRefunds.AsNoTracking().SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
    public static async Task<DateOnly> MinimumDateAsync(IslekDbContext db, Guid receiptId, DateOnly receiptDate, CancellationToken ct)
    {
        var paymentDate = await db.SupplierPayments.Where(x => x.ReceiptId == receiptId).MaxAsync(x => (DateOnly?)x.OperationDate, ct) ?? receiptDate;
        var returnDate = await db.PurchaseReturns.Where(x => x.ReceiptId == receiptId).MaxAsync(x => (DateOnly?)x.OperationDate, ct) ?? receiptDate;
        return paymentDate > returnDate ? paymentDate : returnDate;
    }
}
