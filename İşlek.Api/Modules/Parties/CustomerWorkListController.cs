using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Parties;

[ApiController, TenantAccess, Authorize(Policy = "TenantOwner")]
[Route("api/v1/tenants/{tenantId:guid}/collection-work")]
public sealed class CustomerWorkListController(IslekDbContext db, IUserContext user, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] CustomerWorkFilter filter = CustomerWorkFilter.AllOpen,
        [FromQuery] string? search = null, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 25, CancellationToken ct = default)
    {
        foreach (var key in new[] { "filter", "search", "offset", "limit" })
            if (Request.Query.TryGetValue(key, out var values) && values.Count != 1)
                return Problem(statusCode: 400, title: "Çalışma listesi parametreleri yalnız bir kez gönderilmelidir.");
        try { return Ok(await new CustomerWorkListQuery(db, clock).ReadAsync(user.UserId!.Value, filter, search, offset, limit, ct)); }
        catch (SaleAccessDeniedException) { return Forbid(); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
