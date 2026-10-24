using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Payments;

public sealed class SalePaymentsApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Payment_contract_protects_access_and_updates_sale_summary_customer_balance_and_history()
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
        var sale = (await saleResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var path = root + $"/sales/{sale}/payments"; var input = new { amount = 100, method = "Cash", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"), operationDate = "2026-10-19" }; var key = Guid.NewGuid();
        using var noAuth = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(noAuth, HttpStatusCode.Unauthorized);
        using var noCsrf = await owner.PostAsJsonAsync(path, input); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input); await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);
        using var posted = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(posted, HttpStatusCode.Created);
        using var replayed = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(replayed, HttpStatusCode.OK);
        Assert.Equal(await posted.Content.ReadAsStringAsync(), await replayed.Content.ReadAsStringAsync());
        var settlement = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(100, settlement.GetProperty("paidAmount").GetDecimal()); Assert.Equal(140, settlement.GetProperty("remainingAmount").GetDecimal());
        Assert.Equal(1, settlement.GetProperty("payments").GetArrayLength()); Assert.Equal("Cash", settlement.GetProperty("payments")[0].GetProperty("method").GetString());
        var summary = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{sale}"); Assert.Equal(140, summary.GetProperty("remainingAmount").GetDecimal());
        var customers = await owner.GetFromJsonAsync<JsonElement>(root + "/sales/customer-balances"); Assert.Equal(140, customers[0].GetProperty("receivable").GetDecimal());
        using var tooMuch = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 141, method = "Bank", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank"), operationDate = "2026-10-19" }, Guid.NewGuid());
        await ApiHarness.StatusAsync(tooMuch, HttpStatusCode.Conflict); Assert.Equal("payment_exceeds_remaining", (await tooMuch.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1.001m, method = "Bank", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank"), operationDate = "2026-10-19" }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        using var invalidMethod = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 1, method = "Unknown", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Unknown"), operationDate = "2026-10-19" }, Guid.NewGuid()); await ApiHarness.StatusAsync(invalidMethod, HttpStatusCode.BadRequest);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, input, Guid.NewGuid()); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var hidden = await employee.GetAsync(path); await ApiHarness.StatusAsync(hidden, HttpStatusCode.Forbidden);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer");
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{other}/sales/{sale}/payments", input, Guid.NewGuid()); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var full = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { amount = 140, method = "Card", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Card"), operationDate = "2026-10-19" }, Guid.NewGuid()); await ApiHarness.StatusAsync(full, HttpStatusCode.Created);
        var closed = await owner.GetFromJsonAsync<JsonElement>(path); Assert.Equal(0, closed.GetProperty("remainingAmount").GetDecimal());
        using var again = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input, key); await ApiHarness.StatusAsync(again, HttpStatusCode.OK);
        Assert.Equal(2, (await owner.GetFromJsonAsync<JsonElement>(path)).GetProperty("payments").GetArrayLength());
    }
}
