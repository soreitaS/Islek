using System.ComponentModel.DataAnnotations;
using Islek.Api.Security;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Islek.Api.Modules.Parties;

public sealed record ReminderActivityRequest([Required] ReminderActivity? Activity);

[ApiController, TenantAccess, Authorize(Policy = "TenantOwner")]
[Route("api/v1/tenants/{tenantId:guid}/parties/{customerId:guid}/collection-work")]
public sealed class CustomerWorkController(IslekDbContext db, IUserContext user, TimeProvider clock) : ControllerBase
{
    private CustomerWorkService Service => new(db, clock);
    [HttpGet]
    public Task<IActionResult> Get(Guid customerId, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 25, CancellationToken ct = default) =>
        Execute(async () => Ok(await Service.ReadAsync(customerId, user.UserId!.Value, offset, limit, ct)));

    [HttpGet("reminder")]
    public Task<IActionResult> Reminder(Guid customerId, CancellationToken ct) =>
        Execute(async () => Ok(await Service.PrepareReminderAsync(customerId, user.UserId!.Value, ct)));

    [HttpGet("reminder-attempts")]
    public Task<IActionResult> ReminderAttempts(Guid customerId, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 10, CancellationToken ct = default) =>
        Execute(async () => Ok(await Service.ReadReminderAttemptsAsync(customerId, user.UserId!.Value, offset, limit, ct)));

    [HttpPut("reminder-attempts/{attemptId:guid}")]
    public Task<IActionResult> RecordReminderActivity(Guid customerId, Guid attemptId, ReminderActivityRequest input, CancellationToken ct) =>
        Execute(async () => Ok(await Service.RecordReminderActivityAsync(customerId, user.UserId!.Value, attemptId, input.Activity!.Value, ct)));

    [HttpGet("promises/{promiseId:guid}/history")]
    public Task<IActionResult> History(Guid customerId, Guid promiseId, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 25, CancellationToken ct = default) =>
        Execute(async () => Ok(await Service.HistoryAsync(customerId, promiseId, user.UserId!.Value, offset, limit, ct)));

    [HttpGet("promises")]
    public Task<IActionResult> Promises(Guid customerId, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 25, CancellationToken ct = default) =>
        Execute(async () => Ok(await Service.PromisesAsync(customerId, user.UserId!.Value, offset, limit, ct)));

    [HttpGet("follow-ups")]
    public Task<IActionResult> FollowUps(Guid customerId, [FromQuery, Range(0, int.MaxValue)] int offset = 0,
        [FromQuery, Range(1, 100)] int limit = 25, CancellationToken ct = default) =>
        Execute(async () => Ok(await Service.FollowUpsAsync(customerId, user.UserId!.Value, offset, limit, ct)));

    [HttpPost("commands")]
    public Task<IActionResult> Post(Guid customerId, CustomerWorkInput input, CancellationToken ct) => Execute(async () => {
        if (Request.Headers["Idempotency-Key"].Count != 1 || !Guid.TryParseExact(Request.Headers["Idempotency-Key"], "D", out var key) || key == Guid.Empty)
            return Problem(statusCode: 400, title: "Idempotency-Key başlığında tek bir UUID gereklidir.");
        var posted = await Service.PostAsync(customerId, key, user.UserId!.Value, input, ct);
        return posted.Replayed ? Ok(posted.Result) : StatusCode(201, posted.Result);
    });

    private async Task<IActionResult> Execute(Func<Task<IActionResult>> action)
    {
        foreach (var key in new[] { "offset", "limit" })
            if (Request.Query.TryGetValue(key, out var values) && values.Count != 1) return Problem(statusCode: 400, title: "Sayfalama parametreleri tekrarlanamaz.");
        try { return await action(); }
        catch (SaleAccessDeniedException) { return Forbid(); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (CustomerWorkChangedException) { return Changed(); }
        catch (DbUpdateConcurrencyException) { return Changed(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" }) { return Changed(); }
        catch (CustomerWorkKeyConflictException) { return Problem(statusCode: 409, title: "İşlem anahtarı başka bir komut için kullanılmış.", extensions: new Dictionary<string, object?> { ["code"] = "customer_work_key_conflict" }); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, title: ex.Message); }
    }
    private ObjectResult Changed() => Problem(statusCode: 409, title: "Müşteri takip bilgisi değişti. Güncel kaydı yeniden yükleyin.",
        extensions: new Dictionary<string, object?> { ["code"] = "customer_work_changed" });
}
