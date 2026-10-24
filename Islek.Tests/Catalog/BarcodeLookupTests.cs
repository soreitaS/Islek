using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class BarcodeLookupTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Existing_product_barcode_can_be_assigned_cleared_and_changed_with_owner_csrf_and_version_checks()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        Guid id; uint version;
        await using (var db = database.Context(tenant)) { var product = new Product(Guid.NewGuid(), tenant, "EDIT-BAR", "Ürün"); db.Products.Add(product); await db.SaveChangesAsync(); id = product.Id; version = product.Version; }
        var path = $"/api/v1/tenants/{tenant}/products/{id}/barcode";
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Put, path, new { barcode = "00123", version }); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PutAsJsonAsync(path, new { barcode = "00123", version }); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { version }); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        using var tooLong = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { barcode = new string('x', 129), version }); await ApiHarness.StatusAsync(tooLong, HttpStatusCode.BadRequest);
        using var assigned = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { barcode = "000123", version }); await ApiHarness.StatusAsync(assigned, HttpStatusCode.OK);
        var updated = await assigned.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal("000123", updated.GetProperty("barcode").GetString()); var next = updated.GetProperty("version").GetUInt32();
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { barcode = "DIFFERENT", version }); await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict);
        await using (var db = database.Context(tenant)) { db.Products.Add(new Product(Guid.NewGuid(), tenant, "DUP-BAR", "Diğer ürün", "USED")); await db.SaveChangesAsync(); }
        using var duplicate = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { barcode = "USED", version = next }); await ApiHarness.StatusAsync(duplicate, HttpStatusCode.Conflict); Assert.Equal("barcode_exists", (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Put, path.Replace(tenant.ToString(), other.ToString()), new { barcode = "TEST", version = next }); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var cleared = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { barcode = (string?)null, version = next }); await ApiHarness.StatusAsync(cleared, HttpStatusCode.OK); Assert.Equal(JsonValueKind.Null, (await cleared.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("barcode").ValueKind);
        using var notFound = await owner.GetAsync($"/api/v1/tenants/{tenant}/products/by-barcode?barcode=000123"); await ApiHarness.StatusAsync(notFound, HttpStatusCode.NotFound);
        await using var read = database.Context(tenant); Assert.Empty(await read.StockMovements.ToArrayAsync()); Assert.Empty(await read.Sales.ToArrayAsync());
    }

    [PostgresFact]
    public async Task Exact_lookup_preserves_zeroes_and_special_characters_is_tenant_scoped_and_does_not_write()
    {
        using var app = new ApiHarness(database); using var owner = app.Client();
        await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner); var other = await ApiHarness.CreateTenantAsync(owner, "Diğer işletme");
        Guid productId;
        await using (var db = database.Context(tenant)) {
            var product = new Product(Guid.NewGuid(), tenant, "BARCODE-1", "Ürün", "0000123"); product.SetSellingPrice(123.4567m, 18.25m, PriceMode.TaxInclusive); productId = product.Id;
            var service = new Product(Guid.NewGuid(), tenant, "BARCODE-2", "Hizmet", "+Ab/12?&=#", kind: ProductKind.Service); service.SetSellingPrice(10, 20, PriceMode.TaxExclusive);
            db.Products.AddRange(product, service); await db.SaveChangesAsync();
        }
        await using (var db = database.Context(other)) { db.Products.Add(new Product(Guid.NewGuid(), other, "FOREIGN", "Diğer ürün", "0000123")); await db.SaveChangesAsync(); }
        var path = $"/api/v1/tenants/{tenant}/products/by-barcode?barcode=";
        using var found = await owner.GetAsync(path + "0000123"); await ApiHarness.StatusAsync(found, HttpStatusCode.OK); Assert.True(found.Headers.CacheControl!.NoStore);
        var body = await found.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(productId, body.GetProperty("id").GetGuid()); Assert.Equal("0000123", body.GetProperty("barcode").GetString()); Assert.Equal(123.4567m, body.GetProperty("unitPrice").GetDecimal()); Assert.Equal(0, body.GetProperty("stockQuantity").GetDecimal()); Assert.False(body.TryGetProperty("unitCost", out _));
        using var special = await owner.GetAsync(path + Uri.EscapeDataString("+Ab/12?&=#")); await ApiHarness.StatusAsync(special, HttpStatusCode.OK); Assert.Equal(JsonValueKind.Null, (await special.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("stockQuantity").ValueKind);
        foreach (var code in new[] { "123", "000012", "BARCODE-1", "+ab/12?&=#", "YOK" }) { using var missing = await owner.GetAsync(path + Uri.EscapeDataString(code)); await ApiHarness.StatusAsync(missing, HttpStatusCode.NotFound); }
        using var isolated = await owner.GetAsync(path.Replace(tenant.ToString(), other.ToString()) + "0000123"); await ApiHarness.StatusAsync(isolated, HttpStatusCode.OK); Assert.Equal("FOREIGN", (await isolated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sku").GetString());
        await using var read = database.Context(tenant); Assert.Empty(await read.Sales.ToArrayAsync()); Assert.Empty(await read.StockMovements.ToArrayAsync()); Assert.Empty(await read.PartyMovements.ToArrayAsync());
    }

    [PostgresFact]
    public async Task Lookup_requires_owner_membership_valid_input_and_active_product()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anon = app.Client(); using var outsider = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee); await ApiHarness.RegisterAsync(outsider); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        await using (var db = database.Context(tenant)) {
            var product = new Product(Guid.NewGuid(), tenant, "INACTIVE", "Pasif", "PASIF"); db.Products.Add(product); await db.SaveChangesAsync();
            db.Entry(product).Property(x => x.IsActive).CurrentValue = false; await db.SaveChangesAsync();
        }
        var path = $"/api/v1/tenants/{tenant}/products/by-barcode";
        using var noLogin = await anon.GetAsync(path + "?barcode=PASIF"); await ApiHarness.StatusAsync(noLogin, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path + "?barcode=PASIF"); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var foreign = await outsider.GetAsync(path + "?barcode=PASIF"); await ApiHarness.StatusAsync(foreign, HttpStatusCode.Forbidden);
        using var inactive = await owner.GetAsync(path + "?barcode=PASIF"); await ApiHarness.StatusAsync(inactive, HttpStatusCode.NotFound);
        foreach (var query in new[] { "", "?barcode=", "?barcode=%20%20", "?barcode=" + new string('A', 129) }) { using var invalid = await owner.GetAsync(path + query); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest); }
    }
}
