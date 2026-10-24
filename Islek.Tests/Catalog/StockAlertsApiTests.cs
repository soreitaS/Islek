using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class StockAlertsApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Threshold_and_alert_contracts_protect_access_and_follow_receipts_sales_and_returns()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}"; await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "STOCK", name = "Ürün", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive", minimumStockQuantity = 5 });
        await ApiHarness.StatusAsync(created, HttpStatusCode.Created); var card = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = card.GetProperty("id").GetGuid(); var version = card.GetProperty("version").GetUInt32(); var thresholdPath = root + $"/products/{id}/stock-threshold";
        Assert.Equal("OutOfStock", card.GetProperty("stockStatus").GetString()); Assert.Equal(5, card.GetProperty("minimumStockQuantity").GetDecimal());
        using var noCsrf = await owner.PutAsJsonAsync(thresholdPath, new { minimumStockQuantity = 4, version }); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Put, thresholdPath, new { minimumStockQuantity = 4, version }); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var updated = await ApiHarness.SendAsync(owner, HttpMethod.Put, thresholdPath, new { minimumStockQuantity = 4, version }); await ApiHarness.StatusAsync(updated, HttpStatusCode.OK);
        var newCard = await updated.Content.ReadFromJsonAsync<JsonElement>(); var fresh = newCard.GetProperty("version").GetUInt32(); Assert.NotEqual(version, fresh);
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Put, thresholdPath, new { minimumStockQuantity = 4, version }); await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict);
        Assert.Equal("product_changed", (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        foreach (var minimum in new[] { -1m, 1000001m, 0.00001m })
        {
            using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Put, thresholdPath, new { minimumStockQuantity = minimum, version = fresh }); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Put, thresholdPath, new { version = fresh }); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        using var noVersion = await ApiHarness.SendAsync(owner, HttpMethod.Put, thresholdPath, new { minimumStockQuantity = 5 }); await ApiHarness.StatusAsync(noVersion, HttpStatusCode.BadRequest);
        using var restored = await ApiHarness.SendAsync(owner, HttpMethod.Put, thresholdPath, new { minimumStockQuantity = 5, version = fresh }); await ApiHarness.StatusAsync(restored, HttpStatusCode.OK);
        var alertsPath = root + "/products/stock-alerts";
        using var noAuth = await anonymous.GetAsync(alertsPath); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var initialAlerts = await employee.GetAsync(alertsPath); await ApiHarness.StatusAsync(initialAlerts, HttpStatusCode.OK); Assert.True(initialAlerts.Headers.CacheControl!.NoStore);
        Assert.Equal(1, (await initialAlerts.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("outOfStockCount").GetInt32());
        foreach (var query in new[] { "?filter=Unknown", "?filter=999", "?limit=0", "?limit=101", "?offset=-1" })
        {
            using var invalid = await owner.GetAsync(alertsPath + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = "Cari", isCustomer = true, isSupplier = true });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var receipt = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", new { supplierId = party, operationDate = "2026-10-19", lines = new[] { new { productId = id, quantity = 10, unitPrice = 100, taxRate = 20, priceMode = "TaxExclusive" } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(receipt, HttpStatusCode.Created);
        Assert.Equal(0, (await employee.GetFromJsonAsync<JsonElement>(alertsPath)).GetProperty("totalCount").GetInt32());
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = party, operationDate = "2026-10-19", lines = new[] { new { productId = id, quantity = 7, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created);
        var sale = await saleResponse.Content.ReadFromJsonAsync<JsonElement>(); var alerts = await employee.GetFromJsonAsync<JsonElement>(alertsPath + "?filter=Low&limit=1");
        Assert.Equal(1, alerts.GetProperty("lowCount").GetInt32()); Assert.Equal(3, alerts.GetProperty("entries")[0].GetProperty("stockQuantity").GetDecimal()); Assert.Equal(2, alerts.GetProperty("entries")[0].GetProperty("replenishmentQuantity").GetDecimal());
        foreach (var field in new[] { "unitCost", "unitPrice", "netCost", "totalAmount" }) Assert.DoesNotContain(field, alerts.GetRawText());
        var list = await employee.GetFromJsonAsync<JsonElement>(root + "/products"); Assert.Equal("Low", list[0].GetProperty("stockStatus").GetString());
        using var returned = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale.GetProperty("id").GetGuid()}/returns", new { operationDate = "2026-10-19", reason = "İade", lines = new[] { new { saleLineId = sale.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity = 2 } } }, Guid.NewGuid()); await ApiHarness.StatusAsync(returned, HttpStatusCode.Created);
        var equal = await employee.GetFromJsonAsync<JsonElement>(root + $"/products/{id}"); Assert.Equal("Healthy", equal.GetProperty("stockStatus").GetString());
        using var cleared = await ApiHarness.SendAsync(owner, HttpMethod.Put, thresholdPath, new { minimumStockQuantity = (decimal?)null, version = equal.GetProperty("version").GetUInt32() }); await ApiHarness.StatusAsync(cleared, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, (await cleared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("minimumStockQuantity").ValueKind);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Put, $"/api/v1/tenants/{other}/products/{id}/stock-threshold", new { minimumStockQuantity = 1, version = fresh }); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        Assert.Equal(0, (await owner.GetFromJsonAsync<JsonElement>($"/api/v1/tenants/{other}/products/stock-alerts")).GetProperty("totalCount").GetInt32());
        using var foreignEmployee = await employee.GetAsync($"/api/v1/tenants/{other}/products/stock-alerts"); await ApiHarness.StatusAsync(foreignEmployee, HttpStatusCode.Forbidden);
        using var service = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "SERVICE", name = "Hizmet", unitPrice = 100, taxRate = 20, priceMode = "TaxInclusive", kind = "Service", minimumStockQuantity = 5 }); await ApiHarness.StatusAsync(service, HttpStatusCode.BadRequest);
        await using var db = database.Context(tenant); Assert.Equal(5, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SumAsync(db.StockMovements, x => x.Quantity));
    }
}
