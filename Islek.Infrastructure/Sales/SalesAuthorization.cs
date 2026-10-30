using Islek.Domain.Catalog;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace Islek.Infrastructure.Sales;

public enum SalesOperation { Sell, Collect, Return, Refund }
public sealed class SaleAccessDeniedException : Exception;
public static class SalesAuthorization
{
    public static async Task<TenantMembership> RequireAsync(IslekDbContext db, Guid userId, SalesOperation operation, CancellationToken ct)
    {
        var m = await db.Memberships.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId && x.IsActive, ct);
        if (m is null || (m.Role != MembershipRole.Owner && (m.Role != MembershipRole.Cashier || !(operation switch {
            SalesOperation.Sell => true, SalesOperation.Collect => m.CanCollectPayments,
            SalesOperation.Return => m.CanReturnSales, SalesOperation.Refund => m.CanRefundSales, _ => false })))) throw new SaleAccessDeniedException();
        return m;
    }
    public static async Task OwnSaleAsync(IslekDbContext db, TenantMembership member, Guid saleId, CancellationToken ct)
    {
        if (member.Role != MembershipRole.Owner && !await db.Sales.AnyAsync(x => x.Id == saleId && x.CreatedByUserId == member.UserId, ct)) throw new SaleAccessDeniedException();
    }
    public static void CheckLine(TenantMembership m, Product product, SaleLineInput line)
    {
        if (m.Role == MembershipRole.Owner) return;
        if (!m.CanChangeSalePrices && (line.UnitPrice != product.UnitPrice || line.TaxRate != product.TaxRate || line.PriceMode != product.PriceMode)) throw new SaleAccessDeniedException();
        if (line.DiscountKind == DiscountKind.Percentage && line.DiscountValue > m.MaxDiscountPercent) throw new SaleAccessDeniedException();
        if (line.DiscountKind == DiscountKind.Amount && line.DiscountValue * 100 > decimal.Round(line.Quantity * line.UnitPrice, 2, MidpointRounding.AwayFromZero) * m.MaxDiscountPercent) throw new SaleAccessDeniedException();
    }
}
