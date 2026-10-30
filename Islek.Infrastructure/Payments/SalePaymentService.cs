using Islek.Domain.Finance;
using Islek.Infrastructure.Finance;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Payments;

public sealed record ReceiveSalePayment(decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference = null, Guid? AccountId = null);
public sealed class PaymentConflictException : Exception;
public sealed class PaymentExceedsRemainingException : Exception;
public sealed class PaymentSaleNotFoundException : Exception;

public sealed class SalePaymentService(IslekDbContext db)
{
    public async Task<(SalePayment Payment, bool Replayed)> PostAsync(Guid saleId, Guid key, Guid userId, ReceiveSalePayment input, CancellationToken ct = default)
    {
        Validate(key, userId, saleId, input);
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var result = await PostWithinTransactionAsync(saleId, key, userId, input, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    // Checkout owns the transaction and the tenant posting lock. No nested transaction or lock is opened here.
    internal async Task<(SalePayment Payment, bool Replayed)> PostWithinTransactionAsync(Guid saleId, Guid key, Guid userId, ReceiveSalePayment input, CancellationToken ct, Guid? collectionId = null)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Tahsilat için aktif işlem gereklidir.");
        Validate(key, userId, saleId, input);
        var tenant = db.CurrentTenantId!.Value;
        var canonical = input.AccountId.HasValue ? JsonSerializer.Serialize(new { input.AccountId, SaleId = saleId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" }) : JsonSerializer.Serialize(new { SaleId = saleId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" });
        if (collectionId.HasValue) canonical += $"|collection:{collectionId.Value:D}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        var access = await SalesAuthorization.RequireAsync(db, userId, SalesOperation.Collect, ct);
        await SalesAuthorization.OwnSaleAsync(db, access, saleId, ct);
        var existing = await db.SalePayments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new PaymentConflictException();
            return (existing, true);
        }
        var sale = await db.Sales.AsNoTracking().SingleOrDefaultAsync(x => x.Id == saleId, ct) ?? throw new PaymentSaleNotFoundException();
        var settlement = await SaleSettlementQuery.Read(db, [saleId]).SingleAsync(ct);
        if (input.Amount > settlement.RemainingAmount) throw new PaymentExceedsRemainingException();
        var account = await AccountPosting.ValidateAsync(db, input.AccountId, input.Method, input.OperationDate, input.Amount, false, ct);
        var sequence = checked((await db.SalePayments.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var payment = new SalePayment(key, tenant, userId, sale, input.Amount, input.Method, input.OperationDate, sequence, hash, input.Reference, account, collectionId);
        db.SalePayments.Add(payment); db.PaymentOutbox.Add(new PaymentOutboxEvent(payment));
        if (!collectionId.HasValue) { db.PartyMovements.Add(new PartyMovement(payment)); db.AccountMovements.Add(new AccountMovement(payment)); }
        await db.SaveChangesAsync(ct);
        var persisted = await db.SalePayments.AsNoTracking().SingleAsync(x => x.Id == key, ct);
        return (persisted, false);
    }
    private static void Validate(Guid key, Guid userId, Guid saleId, ReceiveSalePayment input)
    {
        if (key == Guid.Empty || userId == Guid.Empty || saleId == Guid.Empty || input.Amount <= 0 || decimal.Round(input.Amount, 2) != input.Amount || !Enum.IsDefined(input.Method))
            throw new ArgumentException("Geçerli satış, pozitif iki ondalıklı tutar ve tahsilat yöntemi gereklidir.");
    }

}
