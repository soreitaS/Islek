using System.Data;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Reports;

public sealed record OverviewCardCounts(int ProductCount, int PartyCount, int CustomerCount, int SupplierCount);

public sealed class OverviewCardCountsQuery(IslekDbContext db)
{
    public async Task<OverviewCardCounts> ReadAsync(CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        // Match the full card catalogues, including archived products and the General Customer card.
        var products = await db.Products.AsNoTracking().CountAsync(ct);
        var parties = await db.Parties.AsNoTracking().GroupBy(x => 1)
            .Select(g => new { All = g.Count(), Customers = g.Count(x => x.IsCustomer), Suppliers = g.Count(x => x.IsSupplier) })
            .SingleOrDefaultAsync(ct);
        await transaction.CommitAsync(ct);
        return new(products, parties?.All ?? 0, parties?.Customers ?? 0, parties?.Suppliers ?? 0);
    }
}
