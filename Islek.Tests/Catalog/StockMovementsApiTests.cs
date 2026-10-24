using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class StockMovementsApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task History_protects_access_validates_filters_and_exposes_quantities_without_cost_or_prices()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}"; await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "PRODUCT", name = "Ürün", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" });
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C-1", name = "Cari", isCustomer = true, isSupplier = true });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var receipt = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", new { supplierId = party, operationDate = "2026-10-18", reference = "IRS-1", lines = new[] { new { productId = product, quantity = 10, unitPrice = 100, taxRate = 20, priceMode = "TaxExclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(receipt, HttpStatusCode.Created);
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = party, operationDate = "2026-10-19", lines = new[] { new { productId = product, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created); var sale = await saleResponse.Content.ReadFromJsonAsync<JsonElement>();
        using var returned = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale.GetProperty("id").GetGuid()}/returns", new { operationDate = "2026-10-20", reason = "Ambalaj hasarı", lines = new[] { new { saleLineId = sale.GetProperty("lines")[0].GetProperty("id").GetGuid(), quantity = 1 } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(returned, HttpStatusCode.Created);
        var path = root + $"/products/{product}/stock-movements";
        using var response = await owner.GetAsync(path); await ApiHarness.StatusAsync(response, HttpStatusCode.OK); Assert.True(response.Headers.CacheControl!.NoStore);
        var history = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, history.GetProperty("totalCount").GetInt32()); Assert.Equal(9, history.GetProperty("closingQuantity").GetDecimal()); Assert.Equal(9, history.GetProperty("currentQuantity").GetDecimal());
        Assert.Equal(new[] { "GoodsReceipt", "Sale", "SaleReturn" }, history.GetProperty("entries").EnumerateArray().Select(x => x.GetProperty("type").GetString()));
        Assert.Equal(new[] { 10m, 8m, 9m }, history.GetProperty("entries").EnumerateArray().Select(x => x.GetProperty("balance").GetDecimal()));
        Assert.Equal("Cari", history.GetProperty("entries")[0].GetProperty("partyName").GetString());
        var text = await response.Content.ReadAsStringAsync();
        foreach (var secret in new[] { "unitCost", "netCost", "unitPrice", "netAmount", "taxAmount", "requestHash" }) Assert.DoesNotContain(secret, text);
        var filtered = await owner.GetFromJsonAsync<JsonElement>(path + "?from=2026-10-19&to=2026-10-19&limit=1");
        Assert.Equal(10, filtered.GetProperty("openingQuantity").GetDecimal()); Assert.Equal(8, filtered.GetProperty("closingQuantity").GetDecimal()); Assert.Equal(9, filtered.GetProperty("currentQuantity").GetDecimal());
        var paged = await owner.GetFromJsonAsync<JsonElement>(path + "?offset=1&limit=1"); Assert.Equal(10, paged.GetProperty("pageOpeningQuantity").GetDecimal()); Assert.True(paged.GetProperty("hasMore").GetBoolean());
        foreach (var query in new[] { "?from=2026-10-20&to=2026-10-19", "?limit=0", "?limit=101", "?offset=-1", "?from=not-a-date" })
        {
            using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        using var denied = await employee.GetAsync(path); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var unauthenticated = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(unauthenticated, HttpStatusCode.Unauthorized);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/products/{product}/stock-movements"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var noMembership = await employee.GetAsync($"/api/v1/tenants/{other}/products/{product}/stock-movements"); await ApiHarness.StatusAsync(noMembership, HttpStatusCode.Forbidden);
        using var missing = await owner.GetAsync(root + $"/products/{Guid.NewGuid()}/stock-movements"); await ApiHarness.StatusAsync(missing, HttpStatusCode.NotFound);
        using var serviceResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "SERVICE", name = "Hizmet", unitPrice = 100, taxRate = 20, priceMode = "TaxInclusive", kind = "Service" });
        var service = (await serviceResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var serviceHistory = await owner.GetAsync(root + $"/products/{service}/stock-movements"); await ApiHarness.StatusAsync(serviceHistory, HttpStatusCode.BadRequest);
        var card = await owner.GetFromJsonAsync<JsonElement>(root + $"/products/{product}"); Assert.Equal(9, card.GetProperty("stockQuantity").GetDecimal());
    }
}
