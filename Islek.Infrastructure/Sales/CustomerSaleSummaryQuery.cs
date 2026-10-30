using System.Data;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Sales;

// This contract is customer-facing. Never pass entities, costs, account details or internal notes to it.
public sealed record CustomerSaleLine(int Position, string Sku, string Name, string Unit, decimal Quantity,
    decimal UnitPrice, decimal TaxRate, PriceMode PriceMode, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, decimal ReturnedQuantity, DiscountKind DiscountKind = DiscountKind.None, decimal DiscountValue = 0, decimal DiscountAmount = 0);
public sealed record CustomerSaleMoney(string Number, DateOnly OperationDate, PaymentMethod Method, decimal Amount);
public sealed record CustomerSaleReturnLine(string Sku, string Name, string Unit, decimal Quantity, decimal TotalAmount);
public sealed record CustomerSaleReturn(string Number, DateOnly OperationDate, decimal TotalAmount, List<CustomerSaleReturnLine> Lines);
public sealed record CustomerSaleSummary(string BusinessName, string Number, DateOnly OperationDate, string CustomerCode,
    string CustomerName, DateTimeOffset PreparedAtUtc, decimal NetAmount, decimal TaxAmount, decimal TotalAmount,
    decimal ReturnedAmount, decimal AdjustedTotalAmount, decimal PaidAmount, decimal RefundedAmount, decimal NetPaidAmount,
    decimal RemainingAmount, decimal RefundDueAmount, List<CustomerSaleLine> Lines, List<CustomerSaleMoney> Payments,
    List<CustomerSaleReturn> Returns, List<CustomerSaleMoney> Refunds, DateOnly? DueDate = null);

public sealed class CustomerSaleSummaryQuery(IslekDbContext db)
{
    public async Task<CustomerSaleSummary?> ReadAsync(Guid saleId, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var result = await ReadWithinPostingTransactionAsync(saleId, ct);
        await transaction.CommitAsync(ct);
        return result;
    }
    // Caller holds the common financial posting lock and owns the transaction.
    internal async Task<CustomerSaleSummary?> ReadWithinPostingTransactionAsync(Guid saleId, CancellationToken ct)
    {
        var sale = await db.Sales.AsNoTracking().Where(x => x.Id == saleId)
            .Select(x => new { x.Number, x.OperationDate, DueDate = db.SaleDueDateChanges.Any(c => c.SaleId == x.Id) ? db.SaleDueDateChanges.Where(c => c.SaleId == x.Id).OrderByDescending(c => c.Revision).Select(c => c.DueDate).FirstOrDefault() : x.DueDate, x.CustomerCode, x.CustomerName, x.NetAmount, x.TaxAmount, x.TotalAmount }).SingleOrDefaultAsync(ct);
        if (sale is null) return null;
        var businessName = await db.Tenants.Select(x => x.Name).SingleAsync(ct);
        var lines = await db.SaleLines.AsNoTracking().Where(x => x.SaleId == saleId).OrderBy(x => x.Position)
            .Select(x => new CustomerSaleLine(x.Position, x.Sku, x.Name, x.Unit, x.Quantity, x.UnitPrice, x.TaxRate,
                x.PriceMode, x.NetAmount, x.TaxAmount, x.TotalAmount,
                db.SaleReturnLines.Where(r => r.SaleLineId == x.Id).Sum(r => (decimal?)r.Quantity) ?? 0, x.DiscountKind, x.DiscountValue, x.DiscountAmount)).ToListAsync(ct);
        var payments = await db.SalePayments.AsNoTracking().Where(x => x.SaleId == saleId)
            .OrderBy(x => x.OperationDate).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Select(x => new CustomerSaleMoney(x.Number, x.OperationDate, x.Method, x.Amount)).ToListAsync(ct);
        var returns = await db.SaleReturns.AsNoTracking().Where(x => x.SaleId == saleId)
            .OrderBy(x => x.OperationDate).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Select(x => new CustomerSaleReturn(x.Number, x.OperationDate, x.TotalAmount,
                x.Lines.OrderBy(l => l.Sku).ThenBy(l => l.SaleLineId)
                    .Select(l => new CustomerSaleReturnLine(l.Sku, l.Name, l.Unit, l.Quantity, l.TotalAmount)).ToList())).ToListAsync(ct);
        var refunds = await db.SaleRefunds.AsNoTracking().Where(x => x.SaleId == saleId)
            .OrderBy(x => x.OperationDate).ThenBy(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Select(x => new CustomerSaleMoney(x.Number, x.OperationDate, x.Method, x.Amount)).ToListAsync(ct);
        var settlement = await SaleSettlementQuery.Read(db, [saleId]).SingleAsync(ct);
        var result = new CustomerSaleSummary(businessName, sale.Number, sale.OperationDate, sale.CustomerCode, sale.CustomerName,
            DateTimeOffset.UtcNow, sale.NetAmount, sale.TaxAmount, sale.TotalAmount, settlement.ReturnedAmount,
            settlement.AdjustedTotalAmount, settlement.PaidAmount, settlement.RefundedAmount, settlement.NetPaidAmount,
            settlement.RemainingAmount, settlement.RefundDueAmount, lines, payments, returns, refunds, sale.DueDate);
        return result;
    }
}
