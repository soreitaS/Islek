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

public sealed class ProductOpeningStockTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static object Input(string sku, decimal? quantity = 10, decimal? cost = 12.5m,
        string? date = "2026-10-21", string kind = "Stock") => new {
        sku, name = "Başlangıç ürünü", kind, unitPrice = 30, taxRate = 0, priceMode = "TaxExclusive",
        initialStockQuantity = quantity, initialUnitCost = cost, initialStockDate = date
    };

    [PostgresFact]
    public async Task Opening_stock_is_audited_costed_sellable_and_does_not_create_supplier_debt()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client();
        var user = await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var root = $"/api/v1/tenants/{tenant}";
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", Input("OPEN"));
        await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        var card = await created.Content.ReadFromJsonAsync<JsonElement>(); var id = card.GetProperty("id").GetGuid();
        Assert.Equal(10, card.GetProperty("stockQuantity").GetDecimal());
        Assert.DoesNotContain("initialUnitCost", await created.Content.ReadAsStringAsync());
        await using (var db = database.Context(tenant)) {
            var count = await db.StockCounts.SingleAsync();
            Assert.Equal("Başlangıç stoğu", count.Reason); Assert.Equal(user, count.CreatedByUserId);
            Assert.Equal(12.5m, count.UnitCost); Assert.Equal(125, count.NetCost);
            Assert.Equal(0, count.SystemQuantity); Assert.Equal(10, count.CountedQuantity);
            Assert.Single(await db.StockCountOutbox.ToListAsync()); Assert.Empty(await db.PartyMovements.ToListAsync());
        }
        var employeeCard = await employee.GetFromJsonAsync<JsonElement>(root + $"/products/{id}");
        Assert.Equal(10, employeeCard.GetProperty("stockQuantity").GetDecimal());
        using var denied = await ApiHarness.SendAsync(employee, HttpMethod.Post, root + "/products", Input("DENIED"));
        await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var duplicate = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", Input("OPEN"));
        await ApiHarness.StatusAsync(duplicate, HttpStatusCode.Conflict);
        await using (var db = database.Context(tenant)) { Assert.Single(await db.StockMovements.ToListAsync()); Assert.Single(await db.StockCounts.ToListAsync()); }
        using var customerResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code = "C", name = "Müşteri", isCustomer = true, isSupplier = false });
        var customer = (await customerResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var sale = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new {
            customerId = customer, operationDate = "2026-10-21", lines = new[] { new { productId = id, quantity = 2, unitPrice = 30, taxRate = 0, priceMode = "TaxExclusive" } }
        }, Guid.NewGuid());
        await ApiHarness.StatusAsync(sale, HttpStatusCode.Created);
        await using (var db = database.Context(tenant)) {
            Assert.Equal(8, await db.StockMovements.SumAsync(x => x.Quantity));
            Assert.Equal(100, await db.StockMovements.SumAsync(x => x.NetCost));
        }
        var history = await owner.GetFromJsonAsync<JsonElement>(root + $"/products/{id}/stock-movements");
        Assert.Contains(history.GetProperty("entries").EnumerateArray(), x => x.GetProperty("reference").GetString() == "Başlangıç stoğu");
        var otherTenant = await ApiHarness.CreateTenantAsync(owner);
        using var foreign = await owner.GetAsync($"/api/v1/tenants/{otherTenant}/products/{id}");
        await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
    }

    [PostgresFact]
    public async Task Invalid_openings_leave_no_product_and_zero_or_missing_stock_remain_compatible()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var path = $"/api/v1/tenants/{tenant}/products";
        foreach (var input in new[] {
            Input("BAD", -1), Input("BAD", 1000001), Input("BAD", 0.00001m), Input("BAD", cost: null),
            Input("BAD", cost: -1), Input("BAD", cost: 0.00001m), Input("BAD", cost: 1000000001),
            Input("BAD", date: null), Input("BAD", date: "1999-12-31"), Input("BAD", date: "2101-01-01"),
            Input("BAD", kind: "Service"), Input("BAD", 0), Input("BAD", null)
        }) {
            using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input);
            await ApiHarness.StatusAsync(response, HttpStatusCode.BadRequest);
        }
        await using (var db = database.Context(tenant)) { Assert.Empty(await db.Products.ToListAsync()); Assert.Empty(await db.StockCounts.ToListAsync()); }
        foreach (var input in new[] { Input("ZERO", 0, null, null), Input("MISSING", null, null, null), Input("FREE", 2, 0), Input("SERVICE", null, null, null, "Service") }) {
            using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, input);
            await ApiHarness.StatusAsync(response, HttpStatusCode.Created);
        }
        await using (var db = database.Context(tenant)) { Assert.Equal(4, await db.Products.CountAsync()); Assert.Single(await db.StockCounts.ToListAsync()); Assert.Equal(0, await db.StockMovements.SumAsync(x => x.NetCost)); }
    }

    [PostgresFact]
    public async Task Outbox_failure_rolls_back_product_and_opening_together()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); var user = await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        await using var admin = database.Context(tenant, admin: true);
        await admin.Database.ExecuteSqlRawAsync("""
            CREATE FUNCTION islek.fail_opening() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected'; END $$;
            CREATE TRIGGER fail_opening BEFORE INSERT ON islek.stock_count_outbox FOR EACH ROW EXECUTE FUNCTION islek.fail_opening();
            """);
        try {
            await using var db = database.Context(tenant);
            var product = new Product(Guid.NewGuid(), tenant, "ROLLBACK", "Ürün", null, "Adet", ProductKind.Stock);
            await Assert.ThrowsAsync<DbUpdateException>(() => new ProductCreationService(db).CreateAsync(product, user, 3, 15, new(2026, 10, 21), default));
            await using var check = database.Context(tenant);
            Assert.Empty(await check.Products.ToListAsync()); Assert.Empty(await check.StockCounts.ToListAsync());
            Assert.Empty(await check.StockMovements.ToListAsync()); Assert.Empty(await check.StockCountOutbox.ToListAsync());
        }
        finally { await admin.Database.ExecuteSqlRawAsync("DROP TRIGGER fail_opening ON islek.stock_count_outbox; DROP FUNCTION islek.fail_opening();"); }
    }
}
