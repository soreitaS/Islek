using Islek.Domain.Finance;
using Islek.Infrastructure.Finance;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Refunds;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Refunds;

public sealed record RecordSaleRefund(decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference = null, Guid? AccountId = null);
public sealed class RefundConflictException : Exception;
public sealed class RefundExceedsDueException : Exception;
public sealed class RefundSaleNotFoundException : Exception;

public sealed class SaleRefundService(IslekDbContext db)
{
    public async Task<(SaleRefund Refund, bool Replayed)> PostAsync(Guid saleId, Guid key, Guid userId, RecordSaleRefund input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || userId == Guid.Empty || saleId == Guid.Empty || input.Amount <= 0 || decimal.Round(input.Amount, 2) != input.Amount || !Enum.IsDefined(input.Method))
            throw new ArgumentException("Geçerli satış, pozitif iki ondalıklı tutar ve geri ödeme yöntemi gereklidir.");
        var tenant = db.CurrentTenantId ?? throw new InvalidOperationException("İşletme bağlamı gereklidir.");
        var canonical = input.AccountId.HasValue ? JsonSerializer.Serialize(new { input.AccountId, SaleId = saleId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" }) : JsonSerializer.Serialize(new { SaleId = saleId, Amount = input.Amount.ToString("G29", CultureInfo.InvariantCulture), input.Method, input.OperationDate, Reference = input.Reference?.Trim() ?? "" });
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        var access = await SalesAuthorization.RequireAsync(db, userId, SalesOperation.Refund, ct);
        await SalesAuthorization.OwnSaleAsync(db, access, saleId, ct);
        var existing = await db.SaleRefunds.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
        if (existing is not null)
        {
            if (existing.RequestHash != hash) throw new RefundConflictException();
            await transaction.CommitAsync(ct); return (existing, true);
        }
        var sale = await db.Sales.AsNoTracking().SingleOrDefaultAsync(x => x.Id == saleId, ct) ?? throw new RefundSaleNotFoundException();
        var settlement = await SaleSettlementQuery.Read(db, [saleId]).SingleAsync(ct);
        if (input.Amount > settlement.RefundDueAmount) throw new RefundExceedsDueException();
        var minimumDate = await MinimumDateAsync(db, saleId, sale.OperationDate, ct);
        if (input.OperationDate < minimumDate) throw new ArgumentException($"Geri ödeme tarihi kaynak tahsilat/iade tarihlerinden önce olamaz ({minimumDate:yyyy-MM-dd}).");
        var account = await AccountPosting.ValidateAsync(db, input.AccountId, input.Method, input.OperationDate, -input.Amount, false, ct);
        var sequence = checked((await db.SaleRefunds.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence, ct) ?? 0) + 1);
        var refund = new SaleRefund(key, tenant, userId, sale, input.Amount, input.Method, input.OperationDate, sequence, hash, input.Reference, account);
        db.SaleRefunds.Add(refund); db.PartyMovements.Add(new PartyMovement(refund)); db.RefundOutbox.Add(new RefundOutboxEvent(refund));
        db.AccountMovements.Add(new AccountMovement(refund));
        await db.SaveChangesAsync(ct);
        var persisted = await db.SaleRefunds.AsNoTracking().SingleAsync(x => x.Id == key, ct);
        await transaction.CommitAsync(ct); return (persisted, false);
    }
    public static async Task<DateOnly> MinimumDateAsync(IslekDbContext db, Guid saleId, DateOnly saleDate, CancellationToken ct)
    {
        var paymentDate = await db.SalePayments.Where(x => x.SaleId == saleId).MaxAsync(x => (DateOnly?)x.OperationDate, ct) ?? saleDate;
        var returnDate = await db.SaleReturns.Where(x => x.SaleId == saleId).MaxAsync(x => (DateOnly?)x.OperationDate, ct) ?? saleDate;
        return paymentDate > returnDate ? paymentDate : returnDate;
    }
}
