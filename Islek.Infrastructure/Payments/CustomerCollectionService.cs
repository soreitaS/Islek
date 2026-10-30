using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Islek.Domain.Payments;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;
using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;
namespace Islek.Infrastructure.Payments;

public sealed record CollectionPart(CollectionTarget Kind, Guid Id, decimal Amount);
public sealed record ReceiveCustomerCollection(Guid AccountId, decimal Amount, PaymentMethod Method, DateOnly OperationDate, IReadOnlyList<CollectionPart> Allocations, string? Reference = null);
public sealed class CollectionOpenItem
{
    public CollectionTarget Kind { get; init; }
    public Guid Id { get; init; }
    public string Number { get; init; } = "";
    public DateOnly OperationDate { get; init; }
    public decimal RemainingAmount { get; init; }
}
public sealed record CollectionOpenPage(int TotalCount, decimal TotalAmount, int Offset, int Limit, bool HasMore, List<CollectionOpenItem> Entries);
public sealed record CollectionReceipt(Guid Id, string Number, Guid CustomerId, string CustomerName, Guid AccountId, string AccountCode,
    decimal Amount, PaymentMethod Method, DateOnly OperationDate, string? Reference, Guid CreatedByUserId, string CreatedByName, DateTimeOffset RecordedAt);
public sealed record CollectionLineReceipt(Guid Id, CollectionTarget Kind, Guid TargetId, string DocumentNumber, decimal Amount, Guid? SalePaymentId);
public sealed record CollectionDetail(CollectionReceipt Collection, List<CollectionLineReceipt> Allocations);
public sealed record CollectionHistory(int TotalCount,int Offset,int Limit,bool HasMore,List<CollectionReceipt> Entries);
public sealed class CollectionChangedException : Exception;
public sealed class CollectionConflictException : Exception;

public sealed class CustomerCollectionService(IslekDbContext db)
{
    private IQueryable<CollectionOpenItem> OpenItems(Guid customer)
    {
        var sales = db.Sales.AsNoTracking().Where(x => x.CustomerId == customer).Select(s => new {
            s.Id, s.Number, s.OperationDate, Remaining = s.TotalAmount
            - (db.SaleReturns.Where(x => x.SaleId == s.Id).Sum(x => (decimal?)x.TotalAmount) ?? 0)
            - (db.SalePayments.Where(x => x.SaleId == s.Id).Sum(x => (decimal?)x.Amount) ?? 0)
            + (db.SaleRefunds.Where(x => x.SaleId == s.Id).Sum(x => (decimal?)x.Amount) ?? 0)
        }).Where(x => x.Remaining > 0).Select(x => new CollectionOpenItem { Kind=CollectionTarget.Sale, Id=x.Id, Number=x.Number, OperationDate=x.OperationDate, RemainingAmount=x.Remaining });
        var openings = db.PartyOpeningBalances.AsNoTracking().Where(x => x.PartyId == customer && x.Side == PartyBalanceSide.Customer && x.Revision == 1)
            .Select(x => new { x.Id, x.Number, x.OperationDate,
                Balance = db.PartyOpeningBalances.Where(y => y.PartyId == customer && y.Side == PartyBalanceSide.Customer).OrderByDescending(y => y.Revision).Select(y => y.Balance).First(),
                Paid = db.CollectionAllocations.Where(a => a.OpeningBalanceId == x.Id).Sum(a => (decimal?)a.Amount) ?? 0 })
            .Where(x => x.Balance > x.Paid).Select(x => new CollectionOpenItem { Kind=CollectionTarget.Opening, Id=x.Id, Number=x.Number, OperationDate=x.OperationDate, RemainingAmount=x.Balance-x.Paid });
        return sales.Concat(openings);
    }
    public async Task<CollectionOpenPage?> OpenAsync(Guid customer, int offset = 0, int limit = 100, CancellationToken ct = default)
    {
        if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Sayfalama geçersiz.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == customer,ct); if (party is null) return null;
        if (!party.IsCustomer || party.IsGeneralCustomer || !party.IsActive) throw new ArgumentException("Geçerli kayıtlı müşteri seçin.");
        var query = OpenItems(customer); var count = await query.CountAsync(ct); var total = await query.SumAsync(x => (decimal?)x.RemainingAmount,ct) ?? 0;
        var entries = await query.OrderBy(x => x.OperationDate).ThenByDescending(x => x.Kind).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct); return new(count,total,offset,limit,(long)offset+entries.Count<count,entries);
    }
    public async Task<CollectionDetail?> GetAsync(Guid customer, Guid id, CancellationToken ct = default)
    {
        var document = await db.CustomerCollections.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.CustomerId == customer,ct);
        if (document is null) return null;
        var rows = await db.CollectionAllocations.AsNoTracking().Where(x => x.CollectionId == id).OrderBy(x => x.DocumentNumber).ThenBy(x => x.Id).ToListAsync(ct);
        return new(Receipt(document), rows.Select(x => new CollectionLineReceipt(x.Id,x.SaleId.HasValue ? CollectionTarget.Sale : CollectionTarget.Opening,
            x.SaleId ?? x.OpeningBalanceId!.Value,x.DocumentNumber,x.Amount,x.SalePaymentId)).ToList());
    }
    private static CollectionReceipt Receipt(CustomerCollection x) => new(x.Id,x.Number,x.CustomerId,x.CustomerName,x.AccountId,x.AccountCode,
        x.Amount,x.Method,x.OperationDate,x.Reference,x.CreatedByUserId,x.CreatedByName,x.CreatedAtUtc);
    public async Task<CollectionHistory?> HistoryAsync(Guid customer,int offset=0,int limit=25,CancellationToken ct=default)
    {
        if(offset<0 || limit is <1 or >100) throw new ArgumentException("Sayfalama geçersiz.");
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        if(!await db.Parties.AnyAsync(x=>x.Id==customer,ct)) return null;
        var query=db.CustomerCollections.AsNoTracking().Where(x=>x.CustomerId==customer);
        var count=await query.CountAsync(ct); var rows=await query.OrderByDescending(x=>x.OperationDate).ThenByDescending(x=>x.CreatedAtUtc).ThenBy(x=>x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct); return new(count,offset,limit,(long)offset+rows.Count<count,rows.Select(Receipt).ToList());
    }
    public async Task<(Guid Id, bool Replayed)?> PostAsync(Guid customer, Guid key, Guid actor, ReceiveCustomerCollection input, CancellationToken ct = default)
    {
        if (key == Guid.Empty || actor == Guid.Empty || input.AccountId == Guid.Empty || input.Amount is <= 0 or > 1000000000 || decimal.Round(input.Amount,2) != input.Amount || !Enum.IsDefined(input.Method)
            || input.Allocations is null || input.Allocations.Count is < 1 or > 100 || input.Allocations.Any(x => x is null || x.Id == Guid.Empty || !Enum.IsDefined(x.Kind) || x.Amount is <= 0 or > 1000000000 || decimal.Round(x.Amount,2) != x.Amount))
            throw new ArgumentException("Geçerli hesap, pozitif iki ondalıklı tutar ve 1–100 dağıtım kalemi gereklidir.");
        var parts = input.Allocations.OrderBy(x => x.Kind).ThenBy(x => x.Id).ToArray();
        if (parts.Select(x => (x.Kind,x.Id)).Distinct().Count() != parts.Length || parts.Sum(x => x.Amount) != input.Amount) throw new ArgumentException("Aynı kalem tekrarlanamaz; dağıtım toplamı tahsilat tutarına eşit olmalıdır.");
        var hash = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { customer,input.AccountId,input.Method,input.OperationDate,
            Amount=input.Amount.ToString("G29",CultureInfo.InvariantCulture), Reference=input.Reference?.Trim()??"",
            Parts=parts.Select(x => new { x.Kind,x.Id,Amount=x.Amount.ToString("G29",CultureInfo.InvariantCulture) }) })));
        await using var tx = await db.Database.BeginTransactionAsync(ct); await InventoryPostingLock.AcquireAsync(db,db.CurrentTenantId!.Value,ct);
        if (!await db.Memberships.AnyAsync(x => x.UserId == actor && x.IsActive && x.Role == MembershipRole.Owner,ct)) throw new SaleAccessDeniedException();
        var existing = await db.CustomerCollections.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key,ct);
        if (existing is not null) { if (existing.RequestHash != hash) throw new CollectionConflictException(); await tx.CommitAsync(ct); return (existing.Id,true); }
        var party = await db.Parties.AsNoTracking().SingleOrDefaultAsync(x => x.Id == customer,ct); if (party is null) return null;
        var account = await AccountPosting.ValidateAsync(db,input.AccountId,input.Method,input.OperationDate,input.Amount,false,ct);
        var saleIds = parts.Where(x => x.Kind == CollectionTarget.Sale).Select(x => x.Id).ToArray();
        var openingIds = parts.Where(x => x.Kind == CollectionTarget.Opening).Select(x => x.Id).ToArray();
        var items = await OpenItems(customer).Where(x => (x.Kind == CollectionTarget.Sale && saleIds.Contains(x.Id)) || (x.Kind == CollectionTarget.Opening && openingIds.Contains(x.Id))).ToListAsync(ct);
        foreach (var part in parts) {
            var item = items.SingleOrDefault(x => x.Kind == part.Kind && x.Id == part.Id);
            if (item is null || part.Amount > item.RemainingAmount) throw new CollectionChangedException();
            if (input.OperationDate < item.OperationDate) throw new ArgumentException("Tahsilat tarihi seçilen belgenin tarihinden önce olamaz.");
        }
        var sequence = checked((await db.CustomerCollections.Where(x => x.Year == input.OperationDate.Year).MaxAsync(x => (int?)x.Sequence,ct) ?? 0)+1);
        var name = await db.Users.Where(x => x.Id == actor).Select(x => x.DisplayName).SingleAsync(ct);
        var document = new CustomerCollection(key,party,account,input.Amount,input.Method,input.OperationDate,sequence,input.Reference,hash,actor,name);
        db.CustomerCollections.Add(document); await db.SaveChangesAsync(ct);
        foreach (var part in parts) {
            var item = items.Single(x => x.Kind == part.Kind && x.Id == part.Id);
            var allocation = new CollectionAllocation(Guid.NewGuid(),document,part.Kind,part.Id,item.Number,part.Amount);
            if (part.Kind == CollectionTarget.Sale) await new SalePaymentService(db).PostWithinTransactionAsync(part.Id,allocation.Id,actor,
                new(part.Amount,input.Method,input.OperationDate,input.Reference,input.AccountId),ct,document.Id);
            db.CollectionAllocations.Add(allocation);
        }
        db.PartyMovements.Add(new PartyMovement(document)); db.AccountMovements.Add(new AccountMovement(document)); db.CollectionOutbox.Add(new(document));
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return (document.Id,false);
    }
}
