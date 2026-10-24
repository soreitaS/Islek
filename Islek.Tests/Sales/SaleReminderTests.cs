using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class SaleReminderTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static async Task<(Guid Tenant, Guid Sale)> Seed(HttpClient owner)
    {
        await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner, "Hatırlatma İşletmesi");
        var root = $"/api/v1/tenants/{tenant}";
        using var party = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = "Müşteri <script>alert(1)</script>", isCustomer = true, isSupplier = false });
        var customer = (await party.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var product = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "S", name = "Hizmet", kind = "Service", unitPrice = 25, taxRate = 0, priceMode = "TaxInclusive" });
        var productId = (await product.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var sale = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = customer, operationDate = "2026-10-21", reference = "İç açıklama gizli", lines = new[] { new { productId, quantity = 4, unitPrice = 25, taxRate = 0, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(sale, HttpStatusCode.Created);
        return (tenant, (await sale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
    }
    [PostgresFact]
    public async Task Read_uses_latest_due_and_remaining_amount_without_writes_or_internal_notes_and_requires_owner()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        var (tenant, sale) = await Seed(owner); var root = $"/api/v1/tenants/{tenant}"; var path = root + $"/sales/{sale}/reminder";
        var employeeId = await ApiHarness.RegisterAsync(employee); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        using var unauth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(unauth, HttpStatusCode.Unauthorized);
        using var denied = await employee.GetAsync(path); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var changed = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale}/due-date", new { dueDate = "2026-10-25", expectedRevision = 0, reason = "Gizli vade notu" }, Guid.NewGuid()); await ApiHarness.StatusAsync(changed, HttpStatusCode.Created);
        using var account = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/financial-accounts", new { code = "CASH", name = "Kasa", kind = "Cash", openingDate = "2026-10-21", openingBalance = 0 }, Guid.NewGuid());
        var accountId = (await account.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("account").GetProperty("id").GetGuid();
        using var payment = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale}/payments", new { amount = 30, method = "Cash", operationDate = "2026-10-21", accountId }, Guid.NewGuid()); await ApiHarness.StatusAsync(payment, HttpStatusCode.Created);
        await using (var db = database.Context(tenant)) {
            var line = await db.SaleLines.SingleAsync();
            using var returned = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale}/returns", new { operationDate = "2026-10-21", reason = "İade", lines = new[] { new { saleLineId = line.Id, quantity = 1 } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(returned, HttpStatusCode.Created);
        }
        using var response = await owner.GetAsync(path); await ApiHarness.StatusAsync(response, HttpStatusCode.OK); Assert.True(response.Headers.CacheControl!.NoStore);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(); var reminder = body.GetProperty("reminder");
        Assert.False(body.GetProperty("publicBaseConfigured").GetBoolean());
        Assert.Equal(45, reminder.GetProperty("remainingAmount").GetDecimal()); Assert.Equal("2026-10-25", reminder.GetProperty("dueDate").GetString());
        var message = reminder.GetProperty("message").GetString()!;
        Assert.Contains("45,00 TL", message); Assert.Contains("25.10.2026", message); Assert.Contains("Hatırlatma İşletmesi", message);
        foreach (var secret in new[] { "İç açıklama gizli", "Gizli vade notu", "netCost", "unitCost", "accountId", "requestHash" }) Assert.DoesNotContain(secret, body.GetRawText());
        await using (var db = database.Context(tenant)) { Assert.Empty(await db.SaleShareLinks.ToListAsync()); Assert.Equal(45, await db.PartyMovements.SumAsync(x => x.Amount)); }
        using var noConfig = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/link", new { days = 7 }, Guid.NewGuid()); await ApiHarness.StatusAsync(noConfig, HttpStatusCode.BadRequest);
        await using (var db = database.Context(tenant)) Assert.Empty(await db.SaleShareLinks.ToListAsync());
        var other = await ApiHarness.CreateTenantAsync(owner);
        using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/sales/{sale}/reminder"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
    }
    [PostgresFact]
    public async Task Link_is_explicit_idempotent_snapshot_and_stale_or_closed_replays_do_not_offer_old_reminders()
    {
        using var app = new ApiHarness(database, publicBaseUrl: "https://sales.example.test"); using var owner = app.Client(); using var employee = app.Client();
        var (tenant, sale) = await Seed(owner); var root = $"/api/v1/tenants/{tenant}/sales/{sale}"; var path = root + "/reminder/link";
        var employeeId = await ApiHarness.RegisterAsync(employee); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        using var employeePost = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, new { days = 7 }, Guid.NewGuid()); await ApiHarness.StatusAsync(employeePost, HttpStatusCode.Forbidden);
        using var csrf = await owner.PostAsJsonAsync(path, new { days = 7 }); await ApiHarness.StatusAsync(csrf, HttpStatusCode.BadRequest);
        using var missingKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }); await ApiHarness.StatusAsync(missingKey, HttpStatusCode.BadRequest);
        using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 2 }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid();
        using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }, key); await ApiHarness.StatusAsync(response, HttpStatusCode.Created);
        var data = await response.Content.ReadFromJsonAsync<JsonElement>(); var url = data.GetProperty("link").GetProperty("url").GetString()!;
        Assert.StartsWith("https://sales.example.test/s/", url); Assert.Contains(url, data.GetProperty("reminder").GetProperty("message").GetString());
        Assert.Contains("vade tarihi belirtilmemiştir", data.GetProperty("reminder").GetProperty("message").GetString());
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.Equal(await response.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 1 }, key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        using var changed = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/due-date", new { dueDate = "2026-10-26", expectedRevision = 0, reason = "Anlaşma" }, Guid.NewGuid()); await ApiHarness.StatusAsync(changed, HttpStatusCode.Created);
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }, key); await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict); Assert.Equal("reminder_changed", (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var freshKey = Guid.NewGuid();
        using var fresh = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 1 }, freshKey); await ApiHarness.StatusAsync(fresh, HttpStatusCode.Created);
        var freshData = await fresh.Content.ReadFromJsonAsync<JsonElement>(); var freshId = freshData.GetProperty("link").GetProperty("id").GetGuid();
        using var revoked = await ApiHarness.SendAsync(owner, HttpMethod.Delete, root + $"/shares/{freshId}"); await ApiHarness.StatusAsync(revoked, HttpStatusCode.NoContent);
        using var inactive = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 1 }, freshKey); await ApiHarness.StatusAsync(inactive, HttpStatusCode.Conflict);
        Assert.Equal("reminder_link_inactive", (await inactive.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var other = await ApiHarness.CreateTenantAsync(owner);
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{other}/sales/{sale}/reminder/link", new { days = 7 }, Guid.NewGuid()); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        await using (var db = database.Context(tenant)) {
            var line = await db.SaleLines.SingleAsync();
            using var returned = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/returns", new { operationDate = "2026-10-21", reason = "Tam iade", lines = new[] { new { saleLineId = line.Id, quantity = 4 } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(returned, HttpStatusCode.Created);
        }
        using var closedRead = await owner.GetAsync(root + "/reminder"); await ApiHarness.StatusAsync(closedRead, HttpStatusCode.Conflict);
        using var closed = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }, key); await ApiHarness.StatusAsync(closed, HttpStatusCode.Conflict); Assert.Equal("receivable_closed", (await closed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var closedNew = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { days = 7 }, Guid.NewGuid()); await ApiHarness.StatusAsync(closedNew, HttpStatusCode.Conflict);
        await using (var db = database.Context(tenant)) Assert.Equal(2, await db.SaleShareLinks.CountAsync());
    }
}
