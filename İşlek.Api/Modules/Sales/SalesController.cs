using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Catalog;
using Islek.Domain.Payments;
using Islek.Infrastructure.Finance;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Sales;

public sealed record SaleLineRequest(Guid ProductId, [Required] decimal? Quantity, [Required] decimal? UnitPrice,
    [Required] decimal? TaxRate, [Required, EnumDataType(typeof(PriceMode))] PriceMode? PriceMode, [EnumDataType(typeof(DiscountKind))] DiscountKind DiscountKind = DiscountKind.None,
    decimal DiscountValue = 0, [StringLength(500)] string? DiscountReason = null);
public sealed record CheckoutPaymentRequest([Required] Guid? AccountId, [Required, EnumDataType(typeof(PaymentMethod))] PaymentMethod? Method);
public sealed record CheckoutPaymentPartRequest([Required] Guid? AccountId, [Required, EnumDataType(typeof(PaymentMethod))] PaymentMethod? Method, [Required] decimal? Amount);
public sealed record SaleRequest(Guid CustomerId, [Required] DateOnly? OperationDate,
    [Required, MinLength(1), MaxLength(100)] List<SaleLineRequest> Lines, [StringLength(200)] string? Reference = null, DateOnly? DueDate = null, bool UseGeneralCustomer = false, CheckoutPaymentRequest? ImmediatePayment = null, [MinLength(1), MaxLength(10)] List<CheckoutPaymentPartRequest>? ImmediatePayments = null);
// Cost snapshots are intentionally absent from the sales contract.
public sealed record SaleLineResponse(Guid Id, Guid ProductId, int Position, string Sku, string Name, string Unit, ProductKind Kind,
    decimal Quantity, decimal UnitPrice, decimal TaxRate, PriceMode PriceMode, decimal NetAmount, decimal TaxAmount, decimal TotalAmount, DiscountKind DiscountKind = DiscountKind.None, decimal DiscountValue = 0,
    decimal DiscountAmount = 0, decimal DiscountNetAmount = 0, string? DiscountReason = null);
public sealed record SaleResponse(Guid Id, string Number, Guid CustomerId, string CustomerCode, string CustomerName,
    DateOnly OperationDate, string? Reference, decimal NetAmount, decimal TaxAmount, decimal TotalAmount,
    Guid CreatedByUserId, DateTimeOffset CreatedAtUtc, List<SaleLineResponse> Lines, decimal PaidAmount, decimal RemainingAmount, decimal ReturnedAmount, decimal AdjustedTotalAmount, decimal RefundDueAmount, decimal RefundedAmount, decimal NetPaidAmount, DateOnly? DueDate = null, string? CustomerPhone = null, bool PaidAtCheckout = false);

[ApiController]
[Authorize(Policy = "SalesAccess")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales")]
public sealed class SalesController(IslekDbContext db, IUserContext user, VerifiedTenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery, Range(1, 100)] int limit = 100, CancellationToken ct = default)
    {
        var sales = await SalesVisibility.Query(db, tenant, user).OrderByDescending(x => x.CreatedAtUtc).Take(limit).Include(x => x.Lines).ToListAsync(ct);
        var ids = sales.Select(x => x.Id).ToArray();
        var settlements = await SaleSettlementQuery.Read(db, ids).ToDictionaryAsync(x => x.SaleId, ct);
        var dates = await db.SaleDueDateChanges.AsNoTracking().Where(x => ids.Contains(x.SaleId) && !db.SaleDueDateChanges.Any(y => y.SaleId == x.SaleId && y.Revision > x.Revision)).ToListAsync(ct);
        var latest = dates.GroupBy(x => x.SaleId).ToDictionary(g => g.Key, g => g.MaxBy(x => x.Revision)!);
        var customers = sales.Select(x => x.CustomerId).Distinct().ToArray();
        var phones = await db.Parties.AsNoTracking().Where(x => customers.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Phone, ct);
        return Ok(sales.Select(x => ToResponse(x, settlements[x.Id]) with { DueDate = latest.TryGetValue(x.Id, out var change) ? change.DueDate : x.DueDate,
            CustomerPhone = phones.GetValueOrDefault(x.CustomerId) }));
    }
    [HttpGet("available-accounts")]
    [Authorize(Policy = "SalesAccounts")]
    public async Task<IActionResult> AvailableAccounts([FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1,100)] int limit = 100, CancellationToken ct = default)
    {
        var count = await db.FinancialAccounts.CountAsync(ct);
        var entries = await db.FinancialAccounts.AsNoTracking().OrderBy(x => x.Code).ThenBy(x => x.Id).Skip(offset).Take(limit)
            .Select(x => new { x.Id, x.Code, x.Name, x.Kind, x.OpeningDate }).ToListAsync(ct);
        return Ok(new { Entries = entries, Offset = offset, Limit = limit, HasMore = (long)offset + entries.Count < count });
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var sale = await SalesVisibility.Query(db, tenant, user).Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct);
        if (sale is null) return NotFound();
        var settlement = await SaleSettlementQuery.Read(db, [id]).SingleAsync(ct);
        var latest = await db.SaleDueDateChanges.AsNoTracking().Where(x => x.SaleId == id).OrderByDescending(x => x.Revision).FirstOrDefaultAsync(ct);
        return Ok(ToResponse(sale, settlement) with { DueDate = latest is null ? sale.DueDate : latest.DueDate,
            CustomerPhone = await db.Parties.Where(x => x.Id == sale.CustomerId).Select(x => x.Phone).SingleOrDefaultAsync(ct) });
    }
    [HttpGet("customer-balances")]
    [Authorize(Policy = "TenantOwner")]
    public async Task<IActionResult> Balances(CancellationToken ct) => Ok(await db.PartyMovements.AsNoTracking().Where(x => x.SaleId != null || x.PaymentId != null || x.ReturnId != null || x.RefundId != null || x.CollectionId != null || (x.OpeningBalanceId != null && db.PartyOpeningBalances.Any(o => o.Id == x.OpeningBalanceId && o.Side == Islek.Domain.Parties.PartyBalanceSide.Customer)))
        .GroupBy(x => x.PartyId).Select(x => new { PartyId = x.Key, Receivable = x.Sum(m => m.Amount) }).ToListAsync(ct));
    [HttpPost]
    public async Task<IActionResult> Post(SaleRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        if (request.Lines.Any(x => x is null) || request.ImmediatePayments?.Any(x => x is null) == true) return Problem(statusCode: 400, title: "Satış satırı boş olamaz.");
        try
        {
            var input = new PostSale(request.CustomerId, request.OperationDate!.Value, request.Reference,
                request.Lines.Select(x => new SaleLineInput(x.ProductId, x.Quantity!.Value, x.UnitPrice!.Value, x.TaxRate!.Value, x.PriceMode!.Value, x.DiscountKind, x.DiscountValue, x.DiscountReason)).ToArray(), request.DueDate, request.UseGeneralCustomer,
                request.ImmediatePayment is { } p ? new CheckoutPayment(p.AccountId!.Value, p.Method!.Value) : null,
                request.ImmediatePayments?.Select(p => new CheckoutPaymentPart(p.AccountId!.Value, p.Method!.Value, p.Amount!.Value)).ToArray());
            var (sale, replayed) = await new SaleService(db).PostAsync(key, user.UserId!.Value, input, ct);
            var settlement = await SaleSettlementQuery.Read(db, [sale.Id]).SingleAsync(ct);
            return replayed ? Ok(ToResponse(sale, settlement)) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, id = sale.Id }, ToResponse(sale, settlement));
        }
        catch (SaleConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir satış için kullanılmış.", extensions: new Dictionary<string, object?> { ["code"] = "sale_conflict" }); }
        catch (InsufficientStockException ex) { return Problem(statusCode: 409, title: ex.Message, extensions: new Dictionary<string, object?> { ["code"] = "insufficient_stock" }); }
        catch (CheckoutTotalMismatchException ex) { return Problem(statusCode: 400, title: ex.Message, extensions: new Dictionary<string, object?> { ["code"] = "checkout_total_mismatch", ["expectedTotal"] = ex.ExpectedTotal }); }
        catch (AccountRequiredException) { return Problem(statusCode: 400, title: "Peşin satış için tahsilat hesabı seçin.", extensions: new Dictionary<string, object?> { ["code"] = "account_required" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    private static SaleResponse ToResponse(Sale sale, SaleSettlement settlement) => new(sale.Id, sale.Number, sale.CustomerId, sale.CustomerCode, sale.CustomerName,
        sale.OperationDate, sale.Reference, sale.NetAmount, sale.TaxAmount, sale.TotalAmount, sale.CreatedByUserId, sale.CreatedAtUtc,
        sale.Lines.OrderBy(x => x.Position).Select(x => new SaleLineResponse(x.Id, x.ProductId, x.Position, x.Sku, x.Name, x.Unit, x.Kind,
            x.Quantity, x.UnitPrice, x.TaxRate, x.PriceMode, x.NetAmount, x.TaxAmount, x.TotalAmount, x.DiscountKind, x.DiscountValue, x.DiscountAmount, x.DiscountNetAmount, x.DiscountReason)).ToList(), settlement.PaidAmount, settlement.RemainingAmount, settlement.ReturnedAmount, settlement.AdjustedTotalAmount, settlement.RefundDueAmount, settlement.RefundedAmount, settlement.NetPaidAmount, sale.DueDate, PaidAtCheckout: sale.PaidAtCheckout);
}
