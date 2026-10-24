using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Infrastructure.Finance;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Islek.Api.Modules.Finance;

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/pos-commission-expenses")]
public sealed class PosCommissionsController(IslekDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery, Range(0, int.MaxValue)] int offset = 0, [FromQuery, Range(1, 100)] int limit = 50, CancellationToken ct = default)
    {
        try { return Ok(await new PosCommissionQuery(db).ReadAsync(from, to, offset, limit, ct)); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
}
