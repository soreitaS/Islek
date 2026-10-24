using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Tests.Persistence;
using Xunit;

namespace Islek.Tests.Identity;

public sealed class TenantAuthorizationTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Owner_creates_products_and_parties_but_cannot_access_other_tenant()
    {
        using var api = new ApiHarness(database);
        using var a = api.Client();
        using var b = api.Client();
        await ApiHarness.RegisterAsync(a);
        await ApiHarness.RegisterAsync(b);
        var tenantA = await ApiHarness.CreateTenantAsync(a, "İşletme A");
        var tenantB = await ApiHarness.CreateTenantAsync(b, "İşletme B");
        using var created = await ApiHarness.SendAsync(a, HttpMethod.Post, $"/api/v1/tenants/{tenantA}/products", ApiHarness.Product());
        await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        Assert.True(created.Headers.CacheControl?.NoStore);
        var product = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = product.GetProperty("id").GetGuid();
        Assert.Equal(120, product.GetProperty("unitPrice").GetDecimal());
        Assert.True(product.GetProperty("version").GetUInt32() > 0);
        Assert.False(product.TryGetProperty("cost", out _));
        await ApiHarness.StatusAsync(await a.GetAsync(created.Headers.Location!), HttpStatusCode.OK);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(a, HttpMethod.Post, $"/api/v1/tenants/{tenantA}/parties",
            new { code = "CARI-01", name = "Müşteri", isCustomer = true, isSupplier = false }), HttpStatusCode.Created);
        foreach (var path in new[] { "products", "parties", "memberships" })
            await ApiHarness.StatusAsync(await b.GetAsync($"/api/v1/tenants/{tenantA}/{path}"), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(b, HttpMethod.Post, $"/api/v1/tenants/{tenantA}/products", ApiHarness.Product()), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await b.GetAsync($"/api/v1/tenants/{tenantB}/products/{id}"), HttpStatusCode.NotFound);
        Assert.Empty(await b.GetFromJsonAsync<JsonElement[]>($"/api/v1/tenants/{tenantB}/products") ?? []);
        var ownList = await b.GetFromJsonAsync<JsonElement[]>("/api/v1/tenants");
        Assert.Equal(tenantB, Assert.Single(ownList!).GetProperty("tenantId").GetGuid());
    }

    [PostgresFact]
    public async Task Employee_can_read_but_cannot_manage_cards_or_memberships_and_revocation_is_immediate()
    {
        using var api = new ApiHarness(database);
        using var owner = api.Client();
        using var employee = api.Client();
        await ApiHarness.RegisterAsync(owner);
        var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        var membership = await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        foreach (var path in new[] { "products", "parties" })
            await ApiHarness.StatusAsync(await employee.GetAsync($"/api/v1/tenants/{tenant}/{path}"), HttpStatusCode.OK);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(employee, HttpMethod.Post, $"/api/v1/tenants/{tenant}/products", ApiHarness.Product()), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(employee, HttpMethod.Post, $"/api/v1/tenants/{tenant}/parties",
            new { code = "CARI", name = "Cari", isCustomer = true, isSupplier = false }), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await employee.GetAsync($"/api/v1/tenants/{tenant}/memberships"), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(employee, HttpMethod.Post, $"/api/v1/tenants/{tenant}/memberships", new { userId = Guid.NewGuid() }), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"/api/v1/tenants/{tenant}/memberships/{membership}"), HttpStatusCode.NoContent);
        await ApiHarness.StatusAsync(await employee.GetAsync($"/api/v1/tenants/{tenant}/products"), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await employee.GetAsync($"/api/v1/tenants/{tenant}/parties"), HttpStatusCode.Forbidden);
        Assert.Empty(await employee.GetFromJsonAsync<JsonElement[]>("/api/v1/tenants") ?? []);
        await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        await ApiHarness.StatusAsync(await employee.GetAsync($"/api/v1/tenants/{tenant}/products"), HttpStatusCode.OK);
    }

    [PostgresFact]
    public async Task Owner_role_in_one_tenant_does_not_grant_owner_access_in_another()
    {
        using var api = new ApiHarness(database);
        using var a = api.Client();
        using var b = api.Client();
        var userA = await ApiHarness.RegisterAsync(a);
        await ApiHarness.RegisterAsync(b);
        var tenantA = await ApiHarness.CreateTenantAsync(a);
        var tenantB = await ApiHarness.CreateTenantAsync(b);
        await ApiHarness.AddEmployeeAsync(b, tenantB, userA);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(a, HttpMethod.Post, $"/api/v1/tenants/{tenantA}/products", ApiHarness.Product()), HttpStatusCode.Created);
        await ApiHarness.StatusAsync(await a.GetAsync($"/api/v1/tenants/{tenantB}/products"), HttpStatusCode.OK);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(a, HttpMethod.Post, $"/api/v1/tenants/{tenantB}/products", ApiHarness.Product()), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await a.GetAsync($"/api/v1/tenants/{tenantB}/memberships"), HttpStatusCode.Forbidden);
    }

    [PostgresFact]
    public async Task Tenant_or_role_in_payload_and_headers_cannot_override_verified_membership()
    {
        using var api = new ApiHarness(database);
        using var owner = api.Client();
        using var outsider = api.Client();
        await ApiHarness.RegisterAsync(owner);
        await ApiHarness.RegisterAsync(outsider);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        outsider.DefaultRequestHeaders.Add("X-Tenant-Id", tenant.ToString());
        outsider.DefaultRequestHeaders.Add("X-Role", "Owner");
        await ApiHarness.StatusAsync(await outsider.GetAsync($"/api/v1/tenants/{tenant}/products"), HttpStatusCode.Forbidden);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{tenant}/products",
            new { tenantId = Guid.NewGuid(), sku = "SPOOF", name = "Ürün", unitPrice = 10, taxRate = 20, priceMode = "TaxInclusive" }), HttpStatusCode.BadRequest);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{tenant}/memberships",
            new { userId = Guid.NewGuid(), role = "Owner" }), HttpStatusCode.BadRequest);
    }

    [PostgresFact]
    public async Task Duplicate_and_invalid_cards_return_safe_errors_without_database_details()
    {
        using var api = new ApiHarness(database);
        using var owner = api.Client();
        await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        var url = $"/api/v1/tenants/{tenant}/products";
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Post, url, ApiHarness.Product()), HttpStatusCode.Created);
        using var duplicate = await ApiHarness.SendAsync(owner, HttpMethod.Post, url, ApiHarness.Product());
        await ApiHarness.StatusAsync(duplicate, HttpStatusCode.Conflict);
        var error = await duplicate.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Npgsql", error);
        Assert.DoesNotContain("INSERT", error);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Post, url,
            new { sku = "PRECISION", name = "Ürün", unitPrice = 1.12345, taxRate = 20, priceMode = "TaxInclusive" }), HttpStatusCode.BadRequest);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{tenant}/parties",
            new { code = "EMPTY-ROLE", name = "Cari", isCustomer = false, isSupplier = false }), HttpStatusCode.BadRequest);
    }

    [PostgresFact]
    public async Task Owner_cannot_be_removed_and_unknown_member_is_not_added()
    {
        using var api = new ApiHarness(database);
        using var owner = api.Client();
        var userId = await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        var members = await owner.GetFromJsonAsync<JsonElement[]>($"/api/v1/tenants/{tenant}/memberships");
        var membership = Assert.Single(members!).GetProperty("id").GetGuid();
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"/api/v1/tenants/{tenant}/memberships/{membership}"), HttpStatusCode.Conflict);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{tenant}/memberships", new { userId }), HttpStatusCode.Conflict);
        await ApiHarness.StatusAsync(await ApiHarness.SendAsync(owner, HttpMethod.Post, $"/api/v1/tenants/{tenant}/memberships", new { userId = Guid.NewGuid() }), HttpStatusCode.NotFound);
    }
}
