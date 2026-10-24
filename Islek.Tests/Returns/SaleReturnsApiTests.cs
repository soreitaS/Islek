using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Returns;

public sealed class SaleReturnsApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Return_contract_protects_access_uses_original_price_and_exposes_credit_and_statement()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var user = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        await ApiHarness.AddEmployeeAsync(owner, tenant, user);
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "SERVICE", name = "Hizmet", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive", kind = "Service" });
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C-1", name = "Müşteri", isCustomer = true, isSupplier = false });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = party, operationDate = "2026-10-19", lines = new[] { new { productId = product, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created);
        var original = await saleResponse.Content.ReadFromJsonAsync<JsonElement>(); var sale = original.GetProperty("id").GetGuid(); var line = original.GetProperty("lines")[0].GetProperty("id").GetGuid();
        using var payment = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale}/payments", new { amount = 240, method = "Cash", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"), operationDate = "2026-10-19" }, Guid.NewGuid());
        await ApiHarness.StatusAsync(payment, HttpStatusCode.Created);
        var path = root + $"/sales/{sale}/returns"; var input = new { operationDate = "2026-10-19", reason = "Hizmet iptali", lines = new[] { new { saleLineId = line, quantity = 1 } } }; var key = Guid.NewGuid();
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var hidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        Assert.DoesNotContain("unitCost", await posted.Content.ReadAsStringAsync()); Assert.DoesNotContain("netCost", await posted.Content.ReadAsStringAsync());
        using var get = await owner.GetAsync(posted.Headers.Location); await ApiHarness.StatusAsync(get, HttpStatusCode.OK);
        var returns = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(1, returns.GetProperty("returns").GetArrayLength()); Assert.Equal(1, returns.GetProperty("returnableLines")[0].GetProperty("returnableQuantity").GetDecimal());
        var summary = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{sale}");
        Assert.Equal(120, summary.GetProperty("refundDueAmount").GetDecimal()); Assert.Equal(120, summary.GetProperty("returnedAmount").GetDecimal()); Assert.Equal(0, summary.GetProperty("remainingAmount").GetDecimal());
        var list = await owner.GetFromJsonAsync<JsonElement>(root + "/sales"); Assert.Equal(120, list[0].GetProperty("refundDueAmount").GetDecimal());
        var payments = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{sale}/payments"); Assert.Equal(120, payments.GetProperty("refundDueAmount").GetDecimal());
        var balances = await owner.GetFromJsonAsync<JsonElement>(root + "/sales/customer-balances"); Assert.Equal(-120, balances[0].GetProperty("receivable").GetDecimal());
        var statement = await owner.GetFromJsonAsync<JsonElement>(root + $"/parties/{party}/statement"); Assert.Equal(-120, statement.GetProperty("closingBalance").GetDecimal());
        var returnedEntry = Assert.Single(statement.GetProperty("entries").EnumerateArray(), x => x.GetProperty("type").GetString() == "SaleReturn");
        Assert.Equal(120, returnedEntry.GetProperty("credit").GetDecimal()); Assert.Equal("Hizmet iptali", returnedEntry.GetProperty("reference").GetString());
        using var tooMuch = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { operationDate = "2026-10-19", reason = "İade", lines = new[] { new { saleLineId = line, quantity = 2 } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(tooMuch, HttpStatusCode.Conflict); Assert.Equal("return_exceeds_quantity", (await tooMuch.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var tampered = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { operationDate = "2026-10-19", reason = "İade", lines = new[] { new { saleLineId = line, quantity = 1, unitPrice = 1 } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(tampered, HttpStatusCode.BadRequest);
        using var crossLine = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { operationDate = "2026-10-19", reason = "İade", lines = new[] { new { saleLineId = Guid.NewGuid(), quantity = 1 } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(crossLine, HttpStatusCode.BadRequest);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{other}/sales/{sale}/returns", input, Guid.NewGuid()); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var hiddenOther = await owner.GetAsync($"/api/v1/tenants/{other}/sales/{sale}/returns"); await ApiHarness.StatusAsync(hiddenOther, HttpStatusCode.NotFound);
        await using var db = database.Context(tenant); Assert.Empty(db.StockMovements); // service reversal never invents inventory
    }
}
