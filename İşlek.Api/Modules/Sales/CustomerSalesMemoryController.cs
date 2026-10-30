using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Islek.Api.Modules.Sales;

[ApiController]
[TenantAccess]
[Authorize(Policy = "SalesAccess")]
[Route("api/v1/tenants/{tenantId:guid}/sales")]
public sealed class CustomerSalesMemoryController(IslekDbContext db, IUserContext user, TimeProvider clock) : ControllerBase
{
    [HttpGet("last-customer-price")]
    public async Task<IActionResult> LastPrice([FromQuery,Required] Guid? customerId,[FromQuery,Required] Guid? productId,CancellationToken ct)
    {
        try {
            var result = await new CustomerSalesMemoryQuery(db,clock).LastPriceAsync(customerId!.Value,productId!.Value,user.UserId!.Value,ct);
            return result is null ? NotFound() : Ok(result);
        } catch (ArgumentException ex) { return Problem(statusCode:400,title:ex.Message); }
    }
    [HttpGet("{saleId:guid}/repeat-template")]
    public async Task<IActionResult> Repeat(Guid saleId,CancellationToken ct)
    {
        var result = await new CustomerSalesMemoryQuery(db,clock).RepeatAsync(saleId,user.UserId!.Value,ct);
        return result is null ? NotFound() : Ok(result);
    }
}
