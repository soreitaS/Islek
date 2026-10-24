using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Islek.Api.Security;
using Islek.Api.Sharing;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Islek.Infrastructure.Sharing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Islek.Api.Modules.Sales;

public sealed record ReminderLinkRequest([Required] int? Days);

[ApiController]
[Authorize(Policy = "TenantOwner")]
[TenantAccess]
[Route("api/v1/tenants/{tenantId:guid}/sales/{saleId:guid}/reminder")]
public sealed class SaleRemindersController(IslekDbContext db, IUserContext user, SaleShareTokens tokens, SaleShareUrls urls, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(Guid saleId, CancellationToken ct)
    {
        var summary = await new CustomerSaleSummaryQuery(db).ReadAsync(saleId, ct);
        if (summary is null) return NotFound();
        try { return Ok(new { Reminder = SaleReminderBuilder.Build(saleId, summary) with { Phone = await Phone(saleId, ct) }, urls.PublicBaseConfigured }); }
        catch (NoOpenReceivableException) { return Closed(); }
    }
    [HttpPost("link")]
    public async Task<IActionResult> Link(Guid saleId, ReminderLinkRequest request, CancellationToken ct)
    {
        if (!Guid.TryParseExact(Request.Headers["Idempotency-Key"].ToString(), "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Geçerli bir Idempotency-Key gereklidir.");
        if (!urls.PublicBaseConfigured) return Problem(statusCode: 400, title: "Müşteri bağlantısı için internetten erişilebilir HTTPS yayın adresi tanımlanmalıdır.");
        try {
            var (link, replayed) = await new SaleShareService(db, tokens, clock).CreateAsync(saleId, key, user.UserId!.Value, request.Days!.Value, ct, requireReceivable: true);
            var response = urls.Response(link);
            if (response.Url is null) return Problem(statusCode: 409, title: "Bu hatırlatmanın bağlantısı artık aktif değil. Yeni bir bağlantı hazırlayın.", extensions: new Dictionary<string, object?> { ["code"] = "reminder_link_inactive" });
            var summary = JsonSerializer.Deserialize<CustomerSaleSummary>(link.SnapshotJson, SaleShareTokens.JsonOptions)!;
            return StatusCode(replayed ? 200 : 201, new { Reminder = SaleReminderBuilder.Build(saleId, summary, response.Url) with { Phone = await Phone(saleId, ct) }, urls.PublicBaseConfigured, Link = response });
        }
        catch (ShareSaleNotFoundException) { return NotFound(); }
        catch (NoOpenReceivableException) { return Closed(); }
        catch (ReminderChangedException) { return Problem(statusCode: 409, title: "Alacak bilgileri değişti. Güncel mesajı kontrol edip yeni bağlantı oluşturun.", extensions: new Dictionary<string, object?> { ["code"] = "reminder_changed" }); }
        catch (SaleShareConflictException) { return Problem(statusCode: 409, title: "Bu işlem anahtarı farklı bir paylaşım için kullanılmış."); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    private Task<string?> Phone(Guid saleId, CancellationToken ct) =>
        (from sale in db.Sales.AsNoTracking() join party in db.Parties.AsNoTracking() on sale.CustomerId equals party.Id
         where sale.Id == saleId select party.Phone).SingleOrDefaultAsync(ct);
    private ObjectResult Closed() => Problem(statusCode: 409, title: "Bu satışta açık alacak kalmadığı için hatırlatma hazırlanamaz.", extensions: new Dictionary<string, object?> { ["code"] = "receivable_closed" });
}
