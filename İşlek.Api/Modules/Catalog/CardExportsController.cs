using Islek.Api.Security;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Islek.Api.Modules.Catalog;

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[EnableRateLimiting("exports")]
[Route("api/v1/tenants/{tenantId:guid}/card-exports/{kind}")]
public sealed class CardExportsController(IslekDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Download(string kind, CancellationToken ct)
    {
        if (kind is not ("products" or "parties")) return NotFound();
        var file = await CardCsvExport.ReadAsync(db, kind, ct);
        return File(file, "text/csv; charset=utf-8", kind == "products" ? "urunler.csv" : "cariler.csv");
    }
}
