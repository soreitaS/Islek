using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Finance;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Finance;

public sealed record ExpenseRequest([Required] Guid? AccountId, [Required, EnumDataType(typeof(ExpenseCategory))] ExpenseCategory? Category,
    [Required] decimal? Amount, [Required] DateOnly? OperationDate, [Required, StringLength(500)] string Description, [StringLength(200)] string? Reference = null);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/business-expenses")]
public sealed class BusinessExpensesController(IslekDbContext db, IUserContext user) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery, EnumDataType(typeof(ExpenseCategory))] ExpenseCategory? category = null,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        try { return Ok(await new BusinessExpenseService(db).ReadAsync(from, to, category, offset, limit, ct)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var expense = await db.BusinessExpenses.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return expense is null ? NotFound() : Ok(BusinessExpenseService.ToResponse(expense));
    }
    [HttpPost]
    public async Task<IActionResult> Post(ExpenseRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında geçerli bir UUID gereklidir.");
        try {
            var (expense, replayed) = await new BusinessExpenseService(db).PostAsync(key, user.UserId!.Value,
                new(request.AccountId!.Value, request.Category!.Value, request.Amount!.Value, request.OperationDate!.Value, request.Description, request.Reference), ct);
            var result = BusinessExpenseService.ToResponse(expense);
            return replayed ? Ok(result) : CreatedAtAction(nameof(Get), new { tenantId = db.CurrentTenantId, id = expense.Id }, result);
        }
        catch (ExpenseConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir gider için kullanılmış."); }
        catch (InsufficientCashException) { return Problem(statusCode: 409, title: "Gider ödemesi nakit kasanın güncel veya geçmiş bir günün bakiyesini eksiye düşürüyor.", extensions: new Dictionary<string, object?> { ["code"] = "insufficient_cash" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
