using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Sales;

public sealed class SalesApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Sale_requires_customer_stock_csrf_owner_and_key_and_exposes_no_costs()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var path = $"/api/v1/tenants/{tenant}";
        await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/products", ApiHarness.Product());
        await ApiHarness.StatusAsync(productResponse, HttpStatusCode.Created);
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/parties", new { code = "C-01", name = "Müşteri ve tedarikçi", isCustomer = true, isSupplier = true });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var receipt = new { supplierId = party, operationDate = "2026-10-18", lines = new[] { new { productId = product, quantity = 10, unitPrice = 100, taxRate = 20, priceMode = "TaxExclusive" } } };
        using var received = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/goods-receipts", receipt, Guid.NewGuid()); await ApiHarness.StatusAsync(received, HttpStatusCode.Created);
        object Payload(decimal quantity = 2) => new { customerId = party, operationDate = "2026-10-18", lines = new[] { new { productId = product, quantity, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } };
        using var noAuth = await anonymous.GetAsync(path + "/sales"); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var noCsrf = await owner.PostAsJsonAsync(path + "/sales", Payload()); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/sales", Payload()); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid();
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/sales", Payload(), key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/sales", Payload(), key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var sale = await posted.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(240, sale.GetProperty("totalAmount").GetDecimal());
        Assert.False(sale.GetProperty("lines")[0].TryGetProperty("unitCost", out _)); Assert.False(sale.GetProperty("lines")[0].TryGetProperty("netCost", out _));
        using var changed = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/sales", Payload(1), key); await ApiHarness.StatusAsync(changed, HttpStatusCode.Conflict);
        using var insufficient = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/sales", Payload(9), Guid.NewGuid()); await ApiHarness.StatusAsync(insufficient, HttpStatusCode.Conflict);
        Assert.Equal("insufficient_stock", (await insufficient.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var products = await employee.GetFromJsonAsync<JsonElement>(path + "/products"); Assert.Equal(8, products[0].GetProperty("stockQuantity").GetDecimal());
        var customers = await owner.GetFromJsonAsync<JsonElement>(path + "/sales/customer-balances"); Assert.Equal(240, customers[0].GetProperty("receivable").GetDecimal());
        var suppliers = await owner.GetFromJsonAsync<JsonElement>(path + "/goods-receipts/supplier-balances"); Assert.Equal(1200, suppliers[0].GetProperty("payable").GetDecimal());
        using var denied = await ApiHarness.SendAsync(employee, HttpMethod.Post, path + "/sales", Payload(), Guid.NewGuid()); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var hidden = await employee.GetAsync(path + "/sales"); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var hiddenBalance = await employee.GetAsync(path + "/sales/customer-balances"); await ApiHarness.StatusAsync(hiddenBalance, HttpStatusCode.Forbidden);
        using var forgedCost = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/sales", new { customerId = party, operationDate = "2026-10-18", lines = new[] { new { productId = product, quantity = 1, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive", unitCost = 0 } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(forgedCost, HttpStatusCode.BadRequest);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer işletme");
        using var isolated = await owner.GetAsync($"/api/v1/tenants/{other}/sales/{key}"); await ApiHarness.StatusAsync(isolated, HttpStatusCode.NotFound);
    }
}
