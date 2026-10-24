using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class SaleDueDateChangeTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static async Task<(Guid User, Guid Tenant, Guid Sale)> Seed(HttpClient owner, string? due = null)
    {
        var user = await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner);
        var root = $"/api/v1/tenants/{tenant}";
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = "Müşteri", isCustomer = true, isSupplier = false });
        var customer = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "S", name = "Hizmet", kind = "Service", unitPrice = 100, taxRate = 0, priceMode = "TaxInclusive" });
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = customer, operationDate = "2026-10-21", dueDate = due,
            lines = new[] { new { productId = product, quantity = 1, unitPrice = 100, taxRate = 0, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created);
        return (user, tenant, (await saleResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
    }
    private static object Input(string? date, int revision, string reason = "Müşteriyle anlaşıldı") => new { dueDate = date, expectedRevision = revision, reason };

    [PostgresFact]
    public async Task Assign_change_remove_updates_all_current_reads_and_preserves_original_sale_and_shared_snapshot()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); var (user, tenant, sale) = await Seed(owner, "2026-10-22");
        var root = $"/api/v1/tenants/{tenant}/sales"; var path = root + $"/{sale}/due-date";
        using var share = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/{sale}/shares", new { days = 7 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(share, HttpStatusCode.Created);
        string snapshot;
        await using (var db = database.Context(tenant)) snapshot = (await db.SaleShareLinks.SingleAsync()).SnapshotJson;
        var revision = 0;
        foreach (var date in new string?[] { "2026-10-30", null, "2026-10-25" }) {
            using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Input(date, revision), Guid.NewGuid());
            await ApiHarness.StatusAsync(response, HttpStatusCode.Created); revision++;
            var state = await owner.GetFromJsonAsync<JsonElement>(path);
            Assert.Equal(revision, state.GetProperty("revision").GetInt32()); Assert.Equal(date, state.GetProperty("dueDate").GetString());
            var detail = await owner.GetFromJsonAsync<JsonElement>(root + $"/{sale}"); Assert.Equal(date, detail.GetProperty("dueDate").GetString());
            var list = await owner.GetFromJsonAsync<JsonElement>(root); Assert.Equal(date, list[0].GetProperty("dueDate").GetString());
            var report = await owner.GetFromJsonAsync<JsonElement>(root + "/receivables"); Assert.Equal(date, report.GetProperty("entries")[0].GetProperty("dueDate").GetString());
            await using var db = database.Context(tenant);
            Assert.Equal(date is null ? null : DateOnly.Parse(date), (await new CustomerSaleSummaryQuery(db).ReadAsync(sale))!.DueDate);
            Assert.Equal(new DateOnly(2026, 10, 22), (await db.Sales.SingleAsync()).DueDate);
            Assert.Equal(snapshot, (await db.SaleShareLinks.SingleAsync()).SnapshotJson);
            Assert.Equal(100, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Empty(await db.StockMovements.ToListAsync());
        }
        var history = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(3, history.GetProperty("entries").GetArrayLength());
        Assert.Equal(user, history.GetProperty("entries")[0].GetProperty("createdByUserId").GetGuid());
        Assert.Equal("Pilot kullanıcı", history.GetProperty("entries")[0].GetProperty("createdByName").GetString());
        Assert.DoesNotContain("requestHash", history.GetRawText());
        using var nextShare = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/{sale}/shares", new { days = 7 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(nextShare, HttpStatusCode.Created);
        await using (var db = database.Context(tenant)) {
            var newest = await db.SaleShareLinks.OrderByDescending(x => x.CreatedAtUtc).FirstAsync();
            Assert.Equal("2026-10-25", JsonDocument.Parse(newest.SnapshotJson).RootElement.GetProperty("dueDate").GetString());
            Assert.DoesNotContain("Müşteriyle anlaşıldı", newest.SnapshotJson);
        }
    }

    [PostgresFact]
    public async Task Auth_validation_replay_conflict_and_tenant_boundaries_are_enforced()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        var (_, tenant, sale) = await Seed(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var path = $"/api/v1/tenants/{tenant}/sales/{sale}/due-date"; var key = Guid.NewGuid(); var input = Input("2026-10-22", 0);
        using var unauthorized = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(unauthorized, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var forbiddenPost = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(forbiddenPost, HttpStatusCode.Forbidden);
        using var csrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(csrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        foreach (var invalid in new[] { Input("2026-10-20", 0), Input("2101-01-01", 0), Input("2026-10-22", -1), Input("2026-10-22", 0, " "), Input(null, 0) }) {
            using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, invalid, Guid.NewGuid()); await ApiHarness.StatusAsync(response, HttpStatusCode.BadRequest);
        }
        using var missingDate = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { expectedRevision = 0, reason = "Eksik" }, Guid.NewGuid()); await ApiHarness.StatusAsync(missingDate, HttpStatusCode.BadRequest);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var newer = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Input("2026-10-23", 1), Guid.NewGuid()); await ApiHarness.StatusAsync(newer, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Input("2026-10-24", 0), key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, Input("2026-10-24", 0), Guid.NewGuid()); await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict);
        Assert.Equal("due_date_changed", (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var other = await ApiHarness.CreateTenantAsync(owner);
        using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/sales/{sale}/due-date"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var foreignPost = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{other}/sales/{sale}/due-date", input, Guid.NewGuid()); await ApiHarness.StatusAsync(foreignPost, HttpStatusCode.NotFound);
        await using var otherDb = database.Context(other); Assert.Empty(await otherDb.SaleDueDateChanges.IgnoreQueryFilters().ToListAsync());
    }

    [PostgresFact]
    public async Task Concurrent_edits_allow_one_revision_and_posted_audit_cannot_be_modified()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); var (user, tenant, sale) = await Seed(owner);
        async Task<bool> Edit(int day) {
            await using var db = database.Context(tenant);
            try { await new SaleDueDateService(db).PostAsync(sale, Guid.NewGuid(), user, new(new(2026, 10, day), 0, "Yeni anlaşma")); return true; }
            catch (SaleDueDateStaleException) { return false; }
        }
        var results = await Task.WhenAll(Edit(22), Edit(23)); Assert.Single(results, x => x);
        await using var check = database.Context(tenant); var change = await check.SaleDueDateChanges.SingleAsync(); Assert.Equal(1, change.Revision);
        check.Entry(change).Property(x => x.Reason).CurrentValue = "Değiştir";
        await Assert.ThrowsAsync<InvalidOperationException>(() => check.SaveChangesAsync());
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => check.Database.ExecuteSqlRawAsync("UPDATE islek.sale_due_date_changes SET reason = 'bad'"));
    }

    [PostgresFact]
    public async Task Failed_append_rolls_back_and_same_key_can_retry()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); var (user, tenant, sale) = await Seed(owner);
        var key = Guid.NewGuid(); var input = new ChangeSaleDueDate(new(2026, 10, 22), 0, "Anlaşma");
        await using var admin = database.Context(tenant, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_due() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_due BEFORE INSERT ON islek.sale_due_date_changes FOR EACH ROW EXECUTE FUNCTION islek.fail_due();
            """);
        try {
            await using var db = database.Context(tenant);
            await Assert.ThrowsAsync<DbUpdateException>(() => new SaleDueDateService(db).PostAsync(sale, key, user, input));
            await using var check = database.Context(tenant); Assert.Empty(await check.SaleDueDateChanges.ToListAsync()); Assert.Null((await check.Sales.SingleAsync()).DueDate);
        } finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_due ON islek.sale_due_date_changes; DROP FUNCTION islek.fail_due();"); }
        await using var retry = database.Context(tenant); Assert.False((await new SaleDueDateService(retry).PostAsync(sale, key, user, input)).Replayed);
    }
}
