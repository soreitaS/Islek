using Islek.Domain.Parties;
using Islek.Infrastructure.Persistence;

namespace Islek.Infrastructure.Parties;

public enum PromisePaymentStatus { Unpaid, PartiallyPaid, Fulfilled }

public sealed record PromisePaymentProgress(decimal NetCollectedAmount, decimal CoveredAmount,
    decimal RemainingAmount, PromisePaymentStatus Status, bool IsOverdue)
{
    internal static PromisePaymentProgress Calculate(decimal amount, decimal netCollected, DateOnly promisedFor, DateOnly today)
    {
        var covered = Math.Clamp(netCollected, 0, amount);
        var remaining = amount - covered;
        var status = remaining == 0 ? PromisePaymentStatus.Fulfilled
            : covered > 0 ? PromisePaymentStatus.PartiallyPaid : PromisePaymentStatus.Unpaid;
        return new(netCollected, covered, remaining, status, remaining > 0 && promisedFor < today);
    }
}

internal sealed class CustomerPromisePayments(IslekDbContext db)
{
    public IQueryable<PromiseNetCollection> Active(DateOnly today)
    {
        var standalone = from payment in db.SalePayments
            join sale in db.Sales on payment.SaleId equals sale.Id
            where payment.CollectionId == null && !sale.PaidAtCheckout
            select new { payment.CustomerId, payment.OperationDate, payment.CreatedAtUtc, payment.Amount };
        var refunds = from refund in db.SaleRefunds
            join sale in db.Sales on refund.SaleId equals sale.Id
            where !sale.PaidAtCheckout
            select new { refund.CustomerId, refund.OperationDate, refund.CreatedAtUtc, refund.Amount };

        return from promise in db.CustomerPaymentPromises
            where promise.CurrentStatus == PromiseStatus.Active
            join contact in db.CustomerContacts on promise.ContactId equals contact.Id
            let start = contact.ContactedAtUtc
            let startDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(start.UtcDateTime, "Europe/Istanbul"))
            select new PromiseNetCollection {
                PromiseId = promise.Id,
                NetCollected = (standalone.Where(p => p.CustomerId == promise.CustomerId && p.CreatedAtUtc >= start &&
                    p.OperationDate >= startDay && p.OperationDate <= today).Sum(p => (decimal?)p.Amount) ?? 0)
                + (db.CustomerCollections.Where(c => c.CustomerId == promise.CustomerId && c.CreatedAtUtc >= start &&
                    c.OperationDate >= startDay && c.OperationDate <= today).Sum(c => (decimal?)c.Amount) ?? 0)
                - (refunds.Where(r => r.CustomerId == promise.CustomerId && r.CreatedAtUtc >= start &&
                    r.OperationDate >= startDay && r.OperationDate <= today).Sum(r => (decimal?)r.Amount) ?? 0)
            };
    }
}

internal sealed record PromiseNetCollection
{
    public Guid PromiseId { get; init; }
    public decimal NetCollected { get; init; }
}
