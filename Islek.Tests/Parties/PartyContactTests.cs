using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Parties;
using Islek.Infrastructure.Catalog;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Islek.Tests.Parties;

public sealed class PartyContactTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    [Fact]
    public void Phones_normalize_local_and_international_formats_and_reject_unsafe_values()
    {
        foreach (var input in new[] { "0532 123 45 67", "5321234567", "905321234567", "+90 (532) 123-45-67", "0090 532 123 45 67" })
            Assert.Equal("+905321234567", Party.NormalizePhone(input));
        Assert.Equal("+442079460123", Party.NormalizePhone("+44 20 7946 0123"));
        Assert.Null(Party.NormalizePhone("  "));
        foreach (var bad in new[] { "javascript:alert(1)", "+90abc5321234567", "+012345678", "+90532", "+1234567890123456", "+90+5321234567", "+90532\n1234567", "4444444" })
            Assert.Throws<ArgumentException>(() => Party.NormalizePhone(bad));
    }
    [Fact]
    public void Contact_validation_is_atomic_and_fields_can_be_cleared()
    {
        var party = new Party(Guid.NewGuid(), Guid.NewGuid(), "C", "Müşteri", true, false, "05321234567", " old@example.test ");
        Assert.Equal("old@example.test", party.Email);
        foreach (var email in new[] { "bad", "Name <a@example.test>", "a@example.test\r\nBcc:b@example.test", "a@localhost", new string('a', 255) }) {
            Assert.Throws<ArgumentException>(() => party.SetContactDetails("+442079460123", email));
            Assert.Equal("+905321234567", party.Phone); Assert.Equal("old@example.test", party.Email);
        }
        party.SetContactDetails(" ", ""); Assert.Null(party.Phone); Assert.Null(party.Email);
    }
    private static async Task<JsonElement> Create(HttpClient owner, string root, string code = "C", string? phone = "0532 123 45 67", string? email = "c@example.test")
    {
        using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/parties", new { code, name = "Cari", isCustomer = true, isSupplier = true, phone, email });
        await ApiHarness.StatusAsync(response, HttpStatusCode.Created); return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
    [PostgresFact]
    public async Task Contact_api_normalizes_validates_checks_version_and_preserves_tenant_and_owner_boundaries()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var root = $"/api/v1/tenants/{tenant}"; var party = await Create(owner, root); var id = party.GetProperty("id").GetGuid();
        Assert.Equal("+905321234567", party.GetProperty("phone").GetString());
        var path = root + $"/parties/{id}/contact"; var version = party.GetProperty("version").GetUInt32();
        var payload = new { phone = "+44 20 7946 0123", email = "new@example.test", version };
        using var denied = await ApiHarness.SendAsync(employee, HttpMethod.Put, path, payload); await ApiHarness.StatusAsync(denied, HttpStatusCode.Forbidden);
        using var unauth = await ApiHarness.SendAsync(anonymous, HttpMethod.Put, path, payload); await ApiHarness.StatusAsync(unauth, HttpStatusCode.Unauthorized);
        using var csrf = await owner.PutAsJsonAsync(path, payload); await ApiHarness.StatusAsync(csrf, HttpStatusCode.BadRequest);
        using var missing = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { phone = "05321234567", version }); await ApiHarness.StatusAsync(missing, HttpStatusCode.BadRequest);
        using var invalid = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { phone = "bad", email = "a@example.test", version }); await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
        var race = await Task.WhenAll(ApiHarness.SendAsync(owner, HttpMethod.Put, path, payload), ApiHarness.SendAsync(owner, HttpMethod.Put, path, payload with { email = "other@example.test" }));
        Assert.Single(race, x => x.StatusCode == HttpStatusCode.OK); Assert.Single(race, x => x.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in race) response.Dispose();
        var read = await employee.GetFromJsonAsync<JsonElement>(root + $"/parties/{id}"); Assert.Equal("+442079460123", read.GetProperty("phone").GetString());
        using var stale = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, payload); await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict);
        Assert.Equal("party_changed", (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var clear = await ApiHarness.SendAsync(owner, HttpMethod.Put, path, new { phone = (string?)null, email = (string?)null, version = read.GetProperty("version").GetUInt32() }); await ApiHarness.StatusAsync(clear, HttpStatusCode.OK);
        var cleared = await clear.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(JsonValueKind.Null, cleared.GetProperty("phone").ValueKind);
        var legacy = await Create(owner, root, "OLD", null, null); Assert.Equal(JsonValueKind.Null, legacy.GetProperty("email").ValueKind);
        var other = await ApiHarness.CreateTenantAsync(owner);
        using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Put, $"/api/v1/tenants/{other}/parties/{id}/contact", payload); await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        await using var db = database.Context(other); Assert.Empty(await db.Parties.IgnoreQueryFilters().ToListAsync());
    }
    [PostgresFact]
    public async Task Reminder_and_private_sale_use_current_phone_while_public_snapshot_excludes_contact_details()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner); var tenant = await ApiHarness.CreateTenantAsync(owner); var root = $"/api/v1/tenants/{tenant}";
        var party = await Create(owner, root); var customer = party.GetProperty("id").GetGuid();
        using var product = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/products", new { sku = "S", name = "Hizmet", kind = "Service", unitPrice = 100, taxRate = 0, priceMode = "TaxInclusive" });
        var productId = (await product.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, root + "/sales", new { customerId = customer, operationDate = "2026-10-21", lines = new[] { new { productId, quantity = 1, unitPrice = 100, taxRate = 0, priceMode = "TaxInclusive" } } }, Guid.NewGuid());
        var sale = (await saleResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var path = root + $"/sales/{sale}";
        var reminder = await owner.GetFromJsonAsync<JsonElement>(path + "/reminder"); Assert.Equal("+905321234567", reminder.GetProperty("reminder").GetProperty("phone").GetString());
        using var change = await ApiHarness.SendAsync(owner, HttpMethod.Put, root + $"/parties/{customer}/contact", new { phone = "+442079460123", email = "private@example.test", version = party.GetProperty("version").GetUInt32() }); await ApiHarness.StatusAsync(change, HttpStatusCode.OK);
        var current = await owner.GetFromJsonAsync<JsonElement>(path + "/reminder"); Assert.Equal("+442079460123", current.GetProperty("reminder").GetProperty("phone").GetString());
        var privateSale = await owner.GetFromJsonAsync<JsonElement>(path); Assert.Equal("+442079460123", privateSale.GetProperty("customerPhone").GetString());
        var safe = await owner.GetStringAsync(path + "/summary"); Assert.DoesNotContain("phone", safe); Assert.DoesNotContain("private@example.test", safe);
        using var share = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/shares", new { days = 1 }, Guid.NewGuid()); await ApiHarness.StatusAsync(share, HttpStatusCode.Created);
        var sharedPath = (await share.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("link").GetProperty("path").GetString();
        var html = await anonymous.GetStringAsync(sharedPath);
        Assert.DoesNotContain("+442079460123", html); Assert.DoesNotContain("private@example.test", html);
        await using var db = database.Context(tenant);
        var snapshot = (await db.SaleShareLinks.SingleAsync()).SnapshotJson;
        Assert.DoesNotContain("+442079460123", snapshot); Assert.DoesNotContain("private@example.test", snapshot);
        Assert.Equal(100, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Empty(await db.StockMovements.ToListAsync());
    }
    [PostgresFact]
    public async Task Csv_preserves_contacts_and_accepts_legacy_files()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner); await Create(owner, $"/api/v1/tenants/{tenant}");
        await using var db = database.Context(tenant);
        using var stream = await CardCsvExport.ReadAsync(db, "parties"); using var reader = new StreamReader(stream); var csv = await reader.ReadToEndAsync();
        var parsed = CardCsv.Parse("parties", csv, Guid.NewGuid()); Assert.Empty(parsed.Errors); var row = Assert.Single(parsed.Rows); Assert.Empty(row.Errors);
        var restored = CardCsv.Party(row.Values, Guid.NewGuid()); Assert.Equal("+905321234567", restored.Phone); Assert.Equal("c@example.test", restored.Email);
        var legacy = CardCsv.Parse("parties", "Kod;Ad;Musteri;Tedarikci\nOLD;Eski;Evet;Hayir", Guid.NewGuid()); Assert.Empty(legacy.Errors); Assert.Empty(Assert.Single(legacy.Rows).Errors);
        Assert.Null(CardCsv.Party(legacy.Rows[0].Values, Guid.NewGuid()).Phone);
        var bad = CardCsv.Parse("parties", "Kod;Ad;Musteri;Tedarikci;Telefon;Eposta\nC;Ad;Evet;Hayir;javascript:alert(1);bad", Guid.NewGuid()); Assert.NotEmpty(Assert.Single(bad.Rows).Errors);
    }
}
