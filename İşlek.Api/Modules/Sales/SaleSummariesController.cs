using Islek.Api.Security;
using Islek.Api.Sharing;
using Microsoft.AspNetCore.RateLimiting;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Sales;

[ApiController]
[Authorize(Policy = "SalesAccess")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/{saleId:guid}/summary")]
public sealed class SaleSummariesController(IslekDbContext db, SaleSummaryFiles files, VerifiedTenantContext tenant, Islek.Domain.Tenancy.IUserContext user) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid saleId, CancellationToken ct)
    {
        if (!await SalesVisibility.Query(db, tenant, user).AnyAsync(x => x.Id == saleId, ct)) return NotFound();
        var summary = await new CustomerSaleSummaryQuery(db).ReadAsync(saleId, ct);
        return summary is null ? NotFound() : Ok(summary);
    }

    [HttpGet("print")]
    public async Task<IActionResult> Print(Guid saleId, CancellationToken ct)
    {
        if (!await SalesVisibility.Query(db, tenant, user).AnyAsync(x => x.Id == saleId, ct)) return NotFound();
        var summary = await new CustomerSaleSummaryQuery(db).ReadAsync(saleId, ct);
        if (summary is null) return NotFound();
        Response.Headers["X-Robots-Tag"] = "noindex, noarchive";
        ViewData["CustomerPhone"] = await (from sale in db.Sales join party in db.Parties on sale.CustomerId equals party.Id
            where sale.Id == saleId select party.Phone).SingleOrDefaultAsync(ct);
        ViewData["ExportBase"] = $"/api/v1/tenants/{db.CurrentTenantId:D}/sales/{saleId:D}/summary";
        return View("~/Views/Sales/Summary.cshtml", summary);
    }
    [HttpGet("file/{format}")]
    [EnableRateLimiting("exports")]
    public async Task<IActionResult> FileExport(Guid saleId, string format, CancellationToken ct)
    {
        if (format is not ("png" or "pdf")) return BadRequest();
        if (!await SalesVisibility.Query(db, tenant, user).AnyAsync(x => x.Id == saleId, ct)) return NotFound();
        var summary = await new CustomerSaleSummaryQuery(db).ReadAsync(saleId, ct);
        if (summary is null) return NotFound();
        try {
            var bytes = await files.RenderAsync(ControllerContext, summary, format == "png", ct);
            Response.Headers["X-Robots-Tag"] = "noindex, noarchive";
            return File(bytes, format == "png" ? "image/png" : "application/pdf", $"{summary.Number}-satis-ozeti.{format}");
        }
        catch (SummaryImageTooLongException) { return Problem(statusCode: 422, title: "Bu özet tek görsel için çok uzun. PDF seçeneğini kullanın."); }
        catch (SummaryExportUnavailableException) { return Problem(statusCode: 503, title: "Dosya oluşturulamadı. Sunucudaki tarayıcı kurulumunu kontrol edin veya Yazdır / PDF seçeneğini kullanın."); }
    }
}
