using System.ComponentModel.DataAnnotations;
using System.Text;
using Islek.Api.Security;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Islek.Api.Modules.Catalog;

public sealed record PreviewCardsRequest([Required, StringLength(CardCsv.MaxBytes)] string Csv);
public sealed record ConfirmCardsRequest([Required, StringLength(2000000)] string Token);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/card-imports/{kind}")]
public sealed class CardImportsController(IslekDbContext db, IUserContext user, IDataProtectionProvider protection, TimeProvider clock) : ControllerBase
{
    private bool ValidKind(string kind) => kind is "products" or "parties";
    [HttpGet("template")]
    public IActionResult Template(string kind)
    {
        if (!ValidKind(kind)) return NotFound();
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(CardCsv.Template(kind))).ToArray(), "text/csv; charset=utf-8", kind == "products" ? "urun-sablonu.csv" : "cari-sablonu.csv");
    }
    [HttpPost("preview")]
    [RequestSizeLimit(2200000)]
    public async Task<IActionResult> Preview(string kind, PreviewCardsRequest request, CancellationToken ct)
    {
        if (!ValidKind(kind)) return NotFound();
        return Ok(await new CardImportService(db, protection, clock).PreviewAsync(kind, request.Csv, user.UserId!.Value, ct));
    }
    [HttpPost("confirm")]
    [RequestSizeLimit(2200000)]
    public async Task<IActionResult> Confirm(string kind, ConfirmCardsRequest request, CancellationToken ct)
    {
        if (!ValidKind(kind)) return NotFound();
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty) return Problem(statusCode: 400, title: "Geçerli bir Idempotency-Key gereklidir.");
        try {
            var (import, replayed) = await new CardImportService(db, protection, clock).ConfirmAsync(kind, request.Token, key, user.UserId!.Value, ct);
            return Ok(new { import.Id, import.Kind, import.RowCount, import.CreatedAtUtc, import.CreatedByName, Replayed = replayed });
        }
        catch (ImportValidationException ex) { return Conflict(new { Title = ex.Message, Code = "import_changed", ex.Preview }); }
        catch (ImportConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir aktarımda kullanılmış."); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }) {
            return Problem(statusCode: 409, title: "Kartlardan biri başka bir oturumda eklendi. Hiçbir satır kaydedilmedi; dosyayı yeniden önizleyin.", extensions: new Dictionary<string, object?> { ["code"] = "import_changed" });
        }
    }
}
