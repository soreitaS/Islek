using System.Net;
using System.Net.Http.Json;
using System.Text;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Sales;
using Islek.Infrastructure.Catalog;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class CardCsvExportTests
{
    [Fact]
    public void Quoting_keeps_columns_and_guards_formulas_and_numeric_codes_without_losing_import_values()
    {
        foreach (var value in new[] { "=1+1", "+SUM(1)", "-1", "@SUM(1)", "＝1+1", "＋1", "－1", "＠1", "0000123", "1e10", "\t=1+1", "\r=1+1", "\n=1+1", " =1+1", "'Ad", "Ürün; \"alıntı\"\r\nİkinci satır", "Ad;=1+1", "", "Normal ürün" }) {
            var cell = CardCsvExport.Cell(value);
            Assert.StartsWith("\"", cell); Assert.EndsWith("\"", cell);
            Assert.Equal(value.Trim(), CardCsv.Read("Kod;Son\r\n" + cell + ";son\r\n")[1].Values[0]);
        }
        foreach (var value in new[] { "=1", "+1", "-1", "@1", "＝1", "＋1", "－1", "＠1", "0001", "\r=1", "\n=1", "\t=1", " =1" }) Assert.StartsWith("\"\t", CardCsvExport.Cell(value));
        Assert.Equal("\"12,1234\"", CardCsvExport.Cell("12,1234", false));
        Assert.Equal("\"Normal\"", CardCsvExport.Cell("Normal"));
        Assert.Equal("\"a\"\";b\"", CardCsvExport.Cell("a\";b"));
    }
}

public sealed class CardExportTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [PostgresFact]
    public async Task Export_round_trips_product_and_party_fields_and_does_not_write_or_leak_tenant_data()
    {
        var seed = await database.SeedTenantAsync(); var other = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var p = new Product(Guid.NewGuid(), seed.TenantId, "=CSV-EXPORT", "Türkçe; \"ürün\"\r\nİkinci satır", "0000123", "Adet");
        p.SetClassification("=Kategori; özel", "Örnek marka"); p.SetActive(false);
        p.SetSellingPrice(123.4567m, 18.25m, PriceMode.TaxExclusive); p.SetMinimumStockQuantity(2.1234m);
        var service = new Product(Guid.NewGuid(), seed.TenantId, "HIZMET-EXPORT", "+Deneme", unit: "Saat", kind: ProductKind.Service);
        service.SetSellingPrice(0.3333m, 20, PriceMode.TaxInclusive);
        db.Products.AddRange(p, service); db.Parties.Add(new Party(Guid.NewGuid(), seed.TenantId, "000001", "@Cari; \"Türkçe\"\nİkinci satır", true, true)); await db.SaveChangesAsync();
        await using (var foreign = database.Context(other.TenantId)) { foreign.Products.Add(new Product(Guid.NewGuid(), other.TenantId, "FOREIGN-SECRET", "Yabancı gizli ürün")); await foreign.SaveChangesAsync(); }
        await using var productsFile = await CardCsvExport.ReadAsync(db, "products"); var bytes = productsFile.ToArray(); Assert.Equal(new byte[] { 239, 187, 191 }, bytes[..3]);
        var csv = Encoding.UTF8.GetString(bytes); var parsed = CardCsv.Parse("products", csv, other.TenantId); Assert.Empty(parsed.Errors); Assert.All(parsed.Rows, x => Assert.Empty(x.Errors));
        Assert.DoesNotContain("FOREIGN-SECRET", csv); Assert.DoesNotContain("createdBy", csv); Assert.DoesNotContain("unitCost", csv); Assert.DoesNotContain(seed.TenantId.ToString(), csv);
        var restored = CardCsv.Product(parsed.Rows.Single(x => x.Values[0] == p.Sku).Values, other.TenantId);
        Assert.Equal(p.Category, restored.Category); Assert.Equal(p.Brand, restored.Brand); Assert.False(restored.IsActive);
        Assert.Equal(p.Name, restored.Name); Assert.Equal(p.Barcode, restored.Barcode); Assert.Equal(p.UnitPrice, restored.UnitPrice); Assert.Equal(p.TaxRate, restored.TaxRate); Assert.Equal(p.PriceMode, restored.PriceMode); Assert.Equal(p.MinimumStockQuantity, restored.MinimumStockQuantity);
        var restoredService = CardCsv.Product(parsed.Rows.Single(x => x.Values[0] == service.Sku).Values, other.TenantId); Assert.Equal(ProductKind.Service, restoredService.Kind); Assert.Null(restoredService.MinimumStockQuantity); Assert.Equal(service.UnitPrice, restoredService.UnitPrice);
        await using var partiesFile = await CardCsvExport.ReadAsync(db, "parties"); var partiesCsv = Encoding.UTF8.GetString(partiesFile.ToArray()); var parties = CardCsv.Parse("parties", partiesCsv, other.TenantId); Assert.Empty(parties.Errors); Assert.All(parties.Rows, x => Assert.Empty(x.Errors));
        var party = CardCsv.Party(parties.Rows.Single(x => x.Values[0] == "000001").Values, other.TenantId); Assert.True(party.IsCustomer && party.IsSupplier); Assert.Equal("@Cari; \"Türkçe\"\nİkinci satır", party.Name);
        Assert.Empty(await db.CardImports.ToArrayAsync()); Assert.Empty(await db.StockMovements.ToArrayAsync()); Assert.Empty(await db.PartyMovements.ToArrayAsync());
        await using var unresolved = database.Context(null); await using var empty = await CardCsvExport.ReadAsync(unresolved, "products"); Assert.Single(CardCsv.Read(Encoding.UTF8.GetString(empty.ToArray())));
    }

    [PostgresFact]
    public async Task Api_downloads_all_601_cards_with_bom_and_owner_access_and_empty_catalog_has_only_headers()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anon = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var root = $"/api/v1/tenants/{tenant}/card-exports/";
        using var denied = await anon.GetAsync(root + "products"); await ApiHarness.StatusAsync(denied, HttpStatusCode.Unauthorized);
        foreach (var kind in new[] { "products", "parties" }) {
            using var forbidden = await employee.GetAsync(root + kind); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
            using var empty = await owner.GetAsync(root + kind); await ApiHarness.StatusAsync(empty, HttpStatusCode.OK); Assert.Equal(CardCsv.Headers(kind), Assert.Single(CardCsv.Read(await empty.Content.ReadAsStringAsync())).Values);
        }
        await using (var db = database.Context(tenant)) {
            db.Products.AddRange(Enumerable.Range(0, 601).Select(i => new Product(Guid.NewGuid(), tenant, $"EXPORT-{i:000}", $"Türkçe ürün {i}")));
            db.Parties.AddRange(Enumerable.Range(0, 601).Select(i => new Party(Guid.NewGuid(), tenant, $"C-{i:000}", $"Cari {i}", true, i % 2 == 0)));
            await db.SaveChangesAsync();
        }
        foreach (var kind in new[] { "products", "parties" }) {
            using var file = await owner.GetAsync(root + kind); await ApiHarness.StatusAsync(file, HttpStatusCode.OK);
            Assert.True(file.Headers.CacheControl!.NoStore); Assert.Equal("text/csv", file.Content.Headers.ContentType!.MediaType); Assert.Equal("utf-8", file.Content.Headers.ContentType.CharSet);
            Assert.Equal(kind == "products" ? "urunler.csv" : "cariler.csv", file.Content.Headers.ContentDisposition!.FileNameStar);
            var bytes = await file.Content.ReadAsByteArrayAsync(); Assert.Equal(new byte[] { 239, 187, 191 }, bytes[..3]); var text = Encoding.UTF8.GetString(bytes);
            var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries); Assert.Equal(602, lines.Length); Assert.Contains(kind == "products" ? "EXPORT-600" : "C-600", lines[^1]);
        }
        var foreignTenant = await ApiHarness.CreateTenantAsync(owner, "Boş işletme"); using var isolated = await owner.GetAsync(root.Replace(tenant.ToString(), foreignTenant.ToString()) + "products"); await ApiHarness.StatusAsync(isolated, HttpStatusCode.OK); Assert.DoesNotContain("EXPORT-", await isolated.Content.ReadAsStringAsync());
        using var invalid = await owner.GetAsync(root + "sales"); await ApiHarness.StatusAsync(invalid, HttpStatusCode.NotFound);
    }
}
