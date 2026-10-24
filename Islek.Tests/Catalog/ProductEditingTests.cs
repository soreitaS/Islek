using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Infrastructure.Catalog;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class ProductEditingTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static object Edit(uint version, decimal price = 45.1234m, string name = "Yeni ad", string reason = "Fiyat güncellemesi") =>
        new { version, name, unitPrice = price, taxRate = 10, priceMode = "TaxInclusive", category = "Aksesuar", brand = "Örnek", reason };
    private static async Task<JsonElement> Create(HttpClient client, string root)
    {
        using var response = await ApiHarness.SendAsync(client, HttpMethod.Post, root + "/products", new {
            sku = "EDIT", name = "Eski ad", unitPrice = 30, taxRate = 0, priceMode = "TaxExclusive",
            initialStockQuantity = 10, initialUnitCost = 12, initialStockDate = "2026-10-21"
        });
        await ApiHarness.StatusAsync(response, HttpStatusCode.Created);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [PostgresFact]
    public async Task Edits_are_audited_versioned_and_leave_existing_sales_and_stock_unchanged()
    {
        using var app = new ApiHarness(database); using var owner = app.Client();
        var user = await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner);
        var root = $"/api/v1/tenants/{tenant}"; var card = await Create(owner, root);
        var id = card.GetProperty("id").GetGuid(); var version = card.GetProperty("version").GetUInt32();
        using var party = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = "Cari", isCustomer = true, isSupplier = true });
        var customer = (await party.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var saleBody = new { customerId = customer, operationDate = "2026-10-21", lines = new[] { new { productId = id, quantity = 1, unitPrice = 30, taxRate = 0, priceMode = "TaxExclusive" } } };
        using var sale = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", saleBody, Guid.NewGuid());
        await ApiHarness.StatusAsync(sale, HttpStatusCode.Created);
        using var updated = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/products/{id}", Edit(version));
        await ApiHarness.StatusAsync(updated, HttpStatusCode.OK);
        var current = await updated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Aksesuar", current.GetProperty("category").GetString()); Assert.Equal(9, current.GetProperty("stockQuantity").GetDecimal());
        Assert.Equal(45.1234m, current.GetProperty("unitPrice").GetDecimal());
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/products/{id}", Edit(version, 99));
        await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict);
        using var noop = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/products/{id}", Edit(current.GetProperty("version").GetUInt32()));
        await ApiHarness.StatusAsync(noop, HttpStatusCode.OK);
        var history = await owner.GetFromJsonAsync<JsonElement>(root + $"/products/{id}/changes");
        Assert.Equal(1, history.GetProperty("totalCount").GetInt32());
        var change = Assert.Single(history.GetProperty("entries").EnumerateArray());
        Assert.Equal(user, change.GetProperty("createdByUserId").GetGuid());
        Assert.Equal(30, change.GetProperty("before").GetProperty("unitPrice").GetDecimal());
        Assert.Equal(45.1234m, change.GetProperty("after").GetProperty("unitPrice").GetDecimal());
        await using var db = database.Context(tenant);
        var old = await db.SaleLines.SingleAsync(); Assert.Equal("Eski ad", old.Name); Assert.Equal(30, old.UnitPrice); Assert.Equal(0, old.TaxRate);
        Assert.Equal(108, await db.StockMovements.SumAsync(x => x.NetCost));
        var audit = await db.ProductCardChanges.SingleAsync();
        db.Remove(audit); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        using var archived = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/products/{id}/status", new {
            isActive = false, version = current.GetProperty("version").GetUInt32(), reason = "İade denemesi öncesi arşiv"
        });
        await ApiHarness.StatusAsync(archived, HttpStatusCode.OK);
        var originalSale = await sale.Content.ReadFromJsonAsync<JsonElement>();
        using var returned = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + $"/sales/{originalSale.GetProperty("id").GetGuid()}/returns", new {
            operationDate = "2026-10-21", reason = "Arşivdeki ürünün iadesi", lines = new[] { new { saleLineId = old.Id, quantity = 1 } }
        }, Guid.NewGuid());
        await ApiHarness.StatusAsync(returned, HttpStatusCode.Created);
        await using var check = database.Context(tenant);
        var returnLine = await check.SaleReturnLines.SingleAsync();
        Assert.Equal("Eski ad", returnLine.Name); Assert.Equal(30, returnLine.UnitPrice); Assert.Equal(0, returnLine.TaxRate);
        Assert.Equal(10, await check.StockMovements.SumAsync(x => x.Quantity));
        Assert.Equal(120, await check.StockMovements.SumAsync(x => x.NetCost));
    }

    [PostgresFact]
    public async Task Archive_blocks_new_postings_but_keeps_stock_and_can_be_reactivated_with_audit()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        var card = await Create(owner, root); var id = card.GetProperty("id").GetGuid();
        using var archived = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/products/{id}/status", new {
            isActive = false, version = card.GetProperty("version").GetUInt32(), reason = "Artık satılmıyor"
        });
        await ApiHarness.StatusAsync(archived, HttpStatusCode.OK);
        var archivedCard = await archived.Content.ReadFromJsonAsync<JsonElement>(); Assert.False(archivedCard.GetProperty("isActive").GetBoolean());
        using var party = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = "Cari", isCustomer = true, isSupplier = true });
        var partyId = (await party.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var lines = new[] { new { productId = id, quantity = 1, unitPrice = 30, taxRate = 0, priceMode = "TaxExclusive" } };
        using var sale = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = partyId, operationDate = "2026-10-21", lines }, Guid.NewGuid());
        await ApiHarness.StatusAsync(sale, HttpStatusCode.BadRequest);
        using var receipt = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/goods-receipts", new { supplierId = partyId, operationDate = "2026-10-21", lines }, Guid.NewGuid());
        await ApiHarness.StatusAsync(receipt, HttpStatusCode.BadRequest);
        using var active = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/products/{id}/status", new {
            isActive = true, version = archivedCard.GetProperty("version").GetUInt32(), reason = "Tekrar satışta"
        });
        await ApiHarness.StatusAsync(active, HttpStatusCode.OK);
        await using var db = database.Context(tenant); Assert.Equal(10, await db.StockMovements.SumAsync(x => x.Quantity));
        Assert.Equal(2, await db.ProductCardChanges.CountAsync()); Assert.True((await db.Products.SingleAsync()).IsActive);
        var csvProduct = CardCsv.Product(["COPY", "Kart", "", "Adet", "Stok", "1", "20", "Dahil", "", "Aksesuar", "Marka", "Hayir"], tenant);
        Assert.False(csvProduct.IsActive); Assert.Equal("Aksesuar", csvProduct.Category);
    }

    [PostgresFact]
    public async Task Invalid_edits_and_foreign_or_employee_requests_cannot_change_cards()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var root = $"/api/v1/tenants/{tenant}"; var card = await Create(owner, root); var id = card.GetProperty("id").GetGuid(); var version = card.GetProperty("version").GetUInt32();
        foreach (var body in new[] { Edit(version, -1), Edit(version, 0.00001m), Edit(version, name: " "), Edit(version, reason: " ") }) {
            using var bad = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/products/{id}", body);
            await ApiHarness.StatusAsync(bad, HttpStatusCode.BadRequest);
        }
        using var denied = await ApiHarness.SendAsync(employee, HttpMethod.Put, root + $"/products/{id}", Edit(version));
        await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var deniedHistory = await employee.GetAsync(root + $"/products/{id}/changes"); await ApiHarness.StatusAsync(deniedHistory, HttpStatusCode.Forbidden);
        using var deniedArchive = await ApiHarness.SendAsync(employee, HttpMethod.Put, root + $"/products/{id}/status", new { isActive = false, version, reason = "Test" });
        await ApiHarness.StatusAsync(deniedArchive, HttpStatusCode.Forbidden);
        var foreign = await ApiHarness.CreateTenantAsync(owner);
        using var notFound = await ApiHarness.SendAsync(owner, HttpMethod.Put, $"/api/v1/tenants/{foreign}/products/{id}", Edit(version));
        await ApiHarness.StatusAsync(notFound, HttpStatusCode.NotFound);
        await using var db = database.Context(tenant); Assert.Equal("Eski ad", (await db.Products.SingleAsync()).Name); Assert.Empty(await db.ProductCardChanges.ToListAsync());
        await using var other = database.Context(foreign); Assert.Empty(await other.ProductCardChanges.IgnoreQueryFilters().ToListAsync());
    }

    [PostgresFact]
    public async Task Concurrent_edits_have_one_winner_and_history_is_tenant_isolated()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); var user = await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var card = await Create(owner, $"/api/v1/tenants/{tenant}");
        var id = card.GetProperty("id").GetGuid(); var version = card.GetProperty("version").GetUInt32();
        async Task<bool> EditPrice(decimal price) {
            await using var db = database.Context(tenant);
            try { await new ProductEditingService(db).UpdateAsync(id, version, user, "Eşzamanlı fiyat", p => p.SetSellingPrice(price, 0, Islek.Domain.Sales.PriceMode.TaxExclusive), default); return true; }
            catch (ProductChangedException) { return false; }
        }
        Assert.Single(await Task.WhenAll(EditPrice(50), EditPrice(60)), x => x);
        await using (var db = database.Context(tenant)) { Assert.Single(await db.ProductCardChanges.ToListAsync()); }
        var otherTenant = await ApiHarness.CreateTenantAsync(owner);
        await using var other = database.Context(otherTenant);
        Assert.Empty(await other.ProductCardChanges.IgnoreQueryFilters().ToListAsync());
        using var foreignHistory = await owner.GetAsync($"/api/v1/tenants/{otherTenant}/products/{id}/changes");
        await ApiHarness.StatusAsync(foreignHistory, HttpStatusCode.NotFound);
    }

    [PostgresFact]
    public async Task Audit_insert_failure_rolls_back_price_and_metadata()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); var user = await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var card = await Create(owner, $"/api/v1/tenants/{tenant}"); var id = card.GetProperty("id").GetGuid();
        await using var admin = database.Context(tenant, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_product_edit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_product_edit BEFORE INSERT ON islek.product_card_changes FOR EACH ROW EXECUTE FUNCTION islek.fail_product_edit();
            """);
        try {
            await using var db = database.Context(tenant);
            await Assert.ThrowsAsync<DbUpdateException>(() => new ProductEditingService(db).UpdateAsync(id, card.GetProperty("version").GetUInt32(), user, "Test", p => { p.Rename("Yeni"); p.SetSellingPrice(99, 0, Islek.Domain.Sales.PriceMode.TaxExclusive); }, default));
            await using var check = database.Context(tenant); Assert.Equal(30, (await check.Products.SingleAsync()).UnitPrice); Assert.Empty(await check.ProductCardChanges.ToListAsync());
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_product_edit ON islek.product_card_changes; DROP FUNCTION islek.fail_product_edit();"); }
    }
}
