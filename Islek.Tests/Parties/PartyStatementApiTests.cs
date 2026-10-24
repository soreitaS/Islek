using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Parties;

public sealed class PartyStatementApiTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Statement_is_owner_only_tenant_scoped_validates_filters_and_returns_no_cost_or_secret_fields()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var root = $"/api/v1/tenants/{tenant}";
        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "SERVICE", name = "Hizmet", unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive", kind = "Service" });
        var product = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var partyResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C-01", name = "Müşteri", isCustomer = true, isSupplier = false });
        var party = (await partyResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = party, operationDate = "2026-10-18", lines = new[] { new { productId = product, quantity = 2, unitPrice = 120, taxRate = 20, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created);
        var sale = (await saleResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var paid = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{sale}/payments", new { amount = 100, method = "Cash", accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Cash"), operationDate = "2026-10-19", reference = "<script>not-html</script>" }, Guid.NewGuid());
        await ApiHarness.StatusAsync(paid, HttpStatusCode.Created);
        var path = root + $"/parties/{party}/statement";
        using var response = await owner.GetAsync(path); await ApiHarness.StatusAsync(response, HttpStatusCode.OK);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var statement = await response.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(140, statement.GetProperty("closingBalance").GetDecimal());
        Assert.Equal(2, statement.GetProperty("totalCount").GetInt32());
        Assert.Equal("Sale", statement.GetProperty("entries")[0].GetProperty("type").GetString());
        Assert.Equal("Payment", statement.GetProperty("entries")[1].GetProperty("type").GetString());
        var text = await response.Content.ReadAsStringAsync(); Assert.DoesNotContain("unitCost", text); Assert.DoesNotContain("netCost", text); Assert.DoesNotContain("requestHash", text);
        var filtered = await owner.GetFromJsonAsync<JsonElement>(path + "?from=2026-10-19&to=2026-10-19&limit=1");
        Assert.Equal(240, filtered.GetProperty("openingBalance").GetDecimal()); Assert.Equal(140, filtered.GetProperty("closingBalance").GetDecimal());
        foreach (var query in new[] { "?from=2026-10-20&to=2026-10-19", "?limit=0", "?limit=101", "?offset=-1", "?from=not-a-date" })
        {
            using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        }
        using var denied = await employee.GetAsync(path); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var unauthenticated = await anonymous.GetAsync(path); await ApiHarness.StatusAsync(unauthenticated, HttpStatusCode.Unauthorized);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer işletme");
        using var foreignParty = await owner.GetAsync($"/api/v1/tenants/{other}/parties/{party}/statement"); await ApiHarness.StatusAsync(foreignParty, HttpStatusCode.NotFound);
        using var missing = await owner.GetAsync(root + $"/parties/{Guid.NewGuid()}/statement"); await ApiHarness.StatusAsync(missing, HttpStatusCode.NotFound);
        // Reading the statement cannot add another collection or stock movement.
        var history = await owner.GetFromJsonAsync<JsonElement>(root + $"/sales/{sale}/payments"); Assert.Equal(1, history.GetProperty("payments").GetArrayLength());
    }
}
