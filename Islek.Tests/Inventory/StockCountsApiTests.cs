using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Inventory;

public sealed class StockCountsApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Count_contract_protects_access_rejects_stale_stock_and_exposes_audit_without_costs()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        var ownerId = await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}"; await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", ApiHarness.Product());
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "S", name = "Tedarikçi", isCustomer = false, isSupplier = true });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var receipt = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", new { supplierId = party, operationDate = "2026-10-19", lines = new[] { new { productId = product, quantity = 10, unitPrice = 100, taxRate = 20, priceMode = "TaxExclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(receipt, HttpStatusCode.Created);
        var path = root + $"/products/{product}/stock-counts";
        using var stateResponse = await owner.GetAsync(path + "/state"); await ApiHarness.StatusAsync(stateResponse, HttpStatusCode.OK); Assert.True(stateResponse.Headers.CacheControl!.NoStore);
        var state = await stateResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(10, state.GetProperty("systemQuantity").GetDecimal()); Assert.Equal(1, state.GetProperty("expectedRevision").GetInt64()); Assert.False(state.GetProperty("requiresUnitCost").GetBoolean());
        var input = new { expectedQuantity = 10, expectedRevision = 1, countedQuantity = 8, operationDate = "2026-10-19", reason = "Kırık ürün" }; var key = Guid.NewGuid();
        using var noAuth = await anonymous.GetAsync(path + "/state"); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var hidden = await employee.GetAsync(path + "/state"); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { countedQuantity = 8 }, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var count = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(-2, count.GetProperty("difference").GetDecimal());
        Assert.Equal(ownerId, count.GetProperty("createdByUserId").GetGuid()); Assert.Equal("Pilot kullanıcı", count.GetProperty("createdByName").GetString());
        foreach (var secret in new[] { "unitCost", "netCost", "requestHash" }) Assert.DoesNotContain(secret, await posted.Content.ReadAsStringAsync());
        using var get = await owner.GetAsync(posted.Headers.Location); await ApiHarness.StatusAsync(get, HttpStatusCode.OK);
        using var employeeRead = await employee.GetAsync(posted.Headers.Location); await ApiHarness.StatusAsync(employeeRead, HttpStatusCode.Forbidden);
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { countedQuantity = 6 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict); Assert.Equal("stock_changed", (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input with { reason = "Başka" }, key); await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { countedQuantity = 8, reason = "Eksik" }, Guid.NewGuid()); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        using var tampered = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { expectedQuantity = 8, expectedRevision = 2, countedQuantity = 9, operationDate = "2026-10-19", reason = "Fazla", netCost = 0 }, Guid.NewGuid()); await ApiHarness.StatusAsync(tampered, HttpStatusCode.BadRequest);
        var history = await owner.GetFromJsonAsync<JsonElement>(root + $"/products/{product}/stock-movements");
        Assert.Equal(8, history.GetProperty("currentQuantity").GetDecimal());
        var entry = Assert.Single(history.GetProperty("entries").EnumerateArray(), x => x.GetProperty("type").GetString() == "StockCount");
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("partyId").ValueKind); Assert.Equal("Pilot kullanıcı", entry.GetProperty("recordedBy").GetString()); Assert.Equal(2, entry.GetProperty("outgoing").GetDecimal());
        var balances = await owner.GetFromJsonAsync<JsonElement>(root + "/goods-receipts/supplier-balances"); Assert.Equal(1200, balances[0].GetProperty("payable").GetDecimal());
        var card = await employee.GetFromJsonAsync<JsonElement>(root + $"/products/{product}"); Assert.Equal(8, card.GetProperty("stockQuantity").GetDecimal());
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{other}/products/{product}/stock-counts", input, Guid.NewGuid()); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var foreignState = await owner.GetAsync($"/api/v1/tenants/{other}/products/{product}/stock-counts/state"); await ApiHarness.StatusAsync(foreignState, HttpStatusCode.NotFound);
        using var wrongProduct = await owner.GetAsync(root + $"/products/{Guid.NewGuid()}/stock-counts/{count.GetProperty("id").GetGuid()}"); await ApiHarness.StatusAsync(wrongProduct, HttpStatusCode.NotFound);
    }

    [PostgresFact]
    public async Task Opening_count_requires_explicit_initial_cost_and_services_do_not_accept_counts()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", ApiHarness.Product());
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid(); var path = root + $"/products/{product}/stock-counts";
        var state = await owner.GetFromJsonAsync<JsonElement>(path + "/state"); Assert.True(state.GetProperty("requiresUnitCost").GetBoolean());
        var input = new { expectedQuantity = 0, expectedRevision = 0, countedQuantity = 2, operationDate = "2026-10-19", reason = "Açılış sayımı" };
        using var missingCost = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(missingCost, HttpStatusCode.BadRequest);
        foreach (var cost in new[] { -1m, 1000000001m, 0.00001m })
        {
            using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { expectedQuantity = 0, expectedRevision = 0, countedQuantity = 2, operationDate = "2026-10-19", reason = "Sayım", initialUnitCost = cost }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        using var initial = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { expectedQuantity = 0, expectedRevision = 0, countedQuantity = 2, operationDate = "2026-10-19", reason = "Açılış sayımı", initialUnitCost = 50 }, Guid.NewGuid()); await ApiHarness.StatusAsync(initial, HttpStatusCode.Created);
        var current = await owner.GetFromJsonAsync<JsonElement>(path + "/state"); Assert.Equal(2, current.GetProperty("systemQuantity").GetDecimal()); Assert.False(current.GetProperty("requiresUnitCost").GetBoolean());
        using var serviceResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "SERVICE", name = "Hizmet", unitPrice = 100, taxRate = 20, priceMode = "TaxInclusive", kind = "Service" });
        var service = (await serviceResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var serviceState = await owner.GetAsync(root + $"/products/{service}/stock-counts/state"); await ApiHarness.StatusAsync(serviceState, HttpStatusCode.BadRequest);
        using var servicePost = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/products/{service}/stock-counts", input, Guid.NewGuid()); await ApiHarness.StatusAsync(servicePost, HttpStatusCode.BadRequest);
    }
}
