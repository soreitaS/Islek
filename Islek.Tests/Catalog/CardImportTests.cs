using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Infrastructure.Catalog;
using Islek.Infrastructure.Persistence;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Catalog;

public sealed class CardCsvTests
{
    [Fact]
    public void Quoted_fields_bom_newlines_escaped_quotes_and_decimal_comma_are_preserved()
    {
        var csv = "\ufeff" + string.Join(';', CardCsv.Headers("products").Take(9)) + "\r\n" + "P1;\"Türkçe; ürün \"\"adı\"\"\r\nikinci satır\";001234;Adet;Stok;12,3456;20;Dahil;2,5\r\n";
        var parsed = CardCsv.Parse("products", csv, Guid.NewGuid()); var row = Assert.Single(parsed.Rows);
        Assert.Empty(parsed.Errors); Assert.Empty(row.Errors); Assert.Equal(2, row.Line);
        var p = CardCsv.Product(row.Values, Guid.NewGuid()); Assert.Equal("001234", p.Barcode); Assert.Equal(12.3456m, p.UnitPrice); Assert.Contains("\"adı\"", p.Name);
        Assert.Equal(4, CardCsv.Read(csv + "P2;Son;;Adet;Hizmet;0;0;Haric;\r\n")[2].Line);
        Assert.Empty(CardCsv.Parse("parties", "Kod,Ad,Musteri,Tedarikci\nC1,\"Bir, iki\",Evet,Evet", Guid.NewGuid()).Rows[0].Errors);
    }
    [Fact]
    public void Invalid_structure_bounds_duplicates_roles_and_price_precision_have_errors()
    {
        var tenant = Guid.NewGuid();
        foreach (var csv in new[] { "", "Name;Code\nx;y", "Kod;Ad;Musteri;Tedarikci\n\"C1;Ad;Evet;Hayir", new string('x', CardCsv.MaxBytes + 1), "Kod;Ad;Musteri;Tedarikci\nC1;\ufffd;Evet;Hayir", "Kod;Ad;Musteri;Tedarikci\nC1;A\"d;Evet;Hayir" })
            Assert.NotEmpty(CardCsv.Parse("parties", csv, tenant).Errors);
        Assert.NotEmpty(CardCsv.Parse("parties", string.Join(';', CardCsv.Headers("parties")) + "\n" + string.Join('\n', Enumerable.Range(0, 501).Select(i => $"C{i};Ad;Evet;Hayir")), tenant).Errors);
        var duplicate = CardCsv.Parse("products", string.Join(';', CardCsv.Headers("products").Take(9)) + "\np1;Ad;001;Adet;Stok;10;20;Dahil;\nP1;Diğer;001;Adet;Stok;10;20;Dahil;", tenant);
        Assert.All(duplicate.Rows, row => Assert.Equal(2, row.Errors.Count));
        foreach (var row in new[] { "P1;Ad;;Adet;Stok;12.12345;20;Dahil;", "P1;Ad;;Adet;Stok;1.000,00;20;Dahil;", "P1;Ad;;Adet;Stok;1;100.01;Dahil;", "P1;Ad;;Adet;Hizmet;1;20;Dahil;1", "P1;Ad;;Adet;Stok;-1;20;Dahil;", "P1;Ad;;Adet;Stok;1e2;20;Dahil;", "P1;Ad;;Adet;Stok;1;20;Dahil;1000001", "P1;Ad;Eksik" })
            Assert.NotEmpty(Assert.Single(CardCsv.Parse("products", string.Join(';', CardCsv.Headers("products").Take(9)) + "\n" + row, tenant).Rows).Errors);
        foreach (var row in new[] { "C1;Ad;Hayir;Hayir", "C1;Ad;Evet;Yanlis", ";Ad;Evet;Hayir" })
            Assert.NotEmpty(Assert.Single(CardCsv.Parse("parties", "Kod;Ad;Musteri;Tedarikci\n" + row, tenant).Rows).Errors);
    }
}

public sealed class CardImportTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private sealed class Clock : TimeProvider { public DateTimeOffset Now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => Now; }
    private static string Csv(string kind, params string[] rows) => string.Join(';', CardCsv.Headers(kind)) + "\r\n" + string.Join("\r\n", kind == "parties" ? rows.Select(row => row + ";;") : rows.Select(row => row + ";;;Evet"));

    [PostgresFact]
    public async Task Preview_does_not_write_confirm_is_atomic_audited_and_replayed_after_expiry_without_stock_or_balance()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var clock = new Clock(); var service = new CardImportService(db, new EphemeralDataProtectionProvider(), clock); var key = Guid.NewGuid();
        var csv = Csv("products", "IMPORT-1;Türkçe ürün;0000123;Adet;Stok;120,1234;20;Dahil;3", "IMPORT-2;Hizmet;;Saat;Hizmet;50;10;Haric;");
        var preview = await service.PreviewAsync("products", csv, seed.UserId); Assert.NotNull(preview.Token); Assert.Equal(2, preview.ValidCount);
        Assert.False(await db.Products.AnyAsync(x => x.Sku == "IMPORT-1")); Assert.Empty(await db.CardImports.ToArrayAsync());
        var first = await service.ConfirmAsync("products", preview.Token, key, seed.UserId); Assert.False(first.Replayed); Assert.Equal(2, first.Import.RowCount);
        clock.Now = preview.ExpiresAtUtc!.Value.AddMinutes(1); var replay = await service.ConfirmAsync("products", preview.Token, key, seed.UserId); Assert.True(replay.Replayed); Assert.Equal(first.Import.Id, replay.Import.Id);
        Assert.Equal(2, await db.Products.CountAsync(x => x.Sku.StartsWith("IMPORT-"))); Assert.Single(await db.CardImports.ToArrayAsync());
        Assert.Empty(await db.StockMovements.ToArrayAsync()); Assert.Empty(await db.PartyMovements.ToArrayAsync());
        Assert.Equal("0000123", (await db.Products.SingleAsync(x => x.Sku == "IMPORT-1")).Barcode);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfirmAsync("products", preview.Token, Guid.NewGuid(), seed.UserId));
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM islek.card_imports")); Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        db.Entry(first.Import).Property(x => x.RowCount).CurrentValue = 3; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [PostgresFact]
    public async Task Revalidation_after_preview_rejects_all_rows_and_tokens_are_bound_to_tenant_user_kind_and_content()
    {
        var seed = await database.SeedTenantAsync(); var other = await database.SeedTenantAsync(); var protection = new EphemeralDataProtectionProvider(); var clock = new Clock();
        await using var db = database.Context(seed.TenantId); var service = new CardImportService(db, protection, clock);
        var csv = Csv("products", "RACE-1;Ad;99901;Adet;Stok;10;20;Dahil;", "RACE-2;Ad;;Adet;Stok;10;20;Dahil;");
        var preview = await service.PreviewAsync("products", csv, seed.UserId); Assert.NotNull(preview.Token);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfirmAsync("products", preview.Token + "tamper", Guid.NewGuid(), seed.UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfirmAsync("parties", preview.Token, Guid.NewGuid(), seed.UserId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ConfirmAsync("products", preview.Token, Guid.NewGuid(), other.UserId));
        await using (var foreign = database.Context(other.TenantId)) {
            await Assert.ThrowsAsync<ArgumentException>(() => new CardImportService(foreign, protection, clock).ConfirmAsync("products", preview.Token, Guid.NewGuid(), other.UserId));
        }
        db.Products.Add(new Product(Guid.NewGuid(), seed.TenantId, "MANUAL", "Başka kart", "99901")); await db.SaveChangesAsync();
        var rejected = await Assert.ThrowsAsync<ImportValidationException>(() => service.ConfirmAsync("products", preview.Token, Guid.NewGuid(), seed.UserId));
        Assert.Contains(rejected.Preview.Rows[0].Errors, x => x.Contains("barkod")); Assert.False(await db.Products.AnyAsync(x => x.Sku.StartsWith("RACE-"))); Assert.Empty(await db.CardImports.ToArrayAsync());
        var duplicate = await service.PreviewAsync("products", Csv("products", "manual;Yeni;;Adet;Stok;10;20;Dahil;"), seed.UserId); Assert.Null(duplicate.Token); Assert.Contains(duplicate.Rows[0].Errors, x => x.Contains("kod"));
        var fresh = await service.PreviewAsync("parties", Csv("parties", "IMPORT-C1;İki rol;Evet;Evet"), seed.UserId); var key = Guid.NewGuid(); await service.ConfirmAsync("parties", fresh.Token!, key, seed.UserId);
        var different = await service.PreviewAsync("parties", Csv("parties", "IMPORT-C2;Diğer;Hayir;Evet"), seed.UserId);
        await Assert.ThrowsAsync<ImportConflictException>(() => service.ConfirmAsync("parties", different.Token!, key, seed.UserId));
        var party = await db.Parties.SingleAsync(x => x.Code == "IMPORT-C1"); Assert.True(party.IsCustomer && party.IsSupplier);
        await using var foreignRead = database.Context(other.TenantId); Assert.Empty(await foreignRead.CardImports.IgnoreQueryFilters().ToArrayAsync());
        await using var unresolved = database.Context(null); Assert.Empty(await unresolved.CardImports.IgnoreQueryFilters().ToArrayAsync());
    }

    [PostgresFact]
    public async Task Concurrent_identical_confirm_creates_exactly_one_batch()
    {
        var seed = await database.SeedTenantAsync(); var protection = new EphemeralDataProtectionProvider(); var clock = new Clock(); string token;
        await using (var db = database.Context(seed.TenantId)) token = (await new CardImportService(db, protection, clock).PreviewAsync("parties", Csv("parties", "CC-1;Cari;Evet;Hayir"), seed.UserId)).Token!;
        var key = Guid.NewGuid();
        async Task<(CardImport Import, bool Replayed)> Confirm() {
            var options = new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 10 }.ConnectionString).Options;
            await using var db = new IslekDbContext(options, new TestTenantContext(seed.TenantId)); return await new CardImportService(db, protection, clock).ConfirmAsync("parties", token, key, seed.UserId);
        }
        var results = await Task.WhenAll(Confirm(), Confirm()); Assert.Single(results, x => x.Replayed); Assert.Single(results, x => !x.Replayed);
        await using var read = database.Context(seed.TenantId); Assert.Single(await read.CardImports.ToArrayAsync()); Assert.Single(await read.Parties.Where(x => x.Code == "CC-1").ToArrayAsync());
    }

    [PostgresFact]
    public async Task Api_requires_owner_csrf_and_explicit_confirmation_and_500_records_are_all_imported()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var employee = app.Client(); using var anon = app.Client();
        await ApiHarness.RegisterAsync(owner); var employeeId = await ApiHarness.RegisterAsync(employee); var tenant = await ApiHarness.CreateTenantAsync(owner); await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var path = $"/api/v1/tenants/{tenant}/card-imports/products";
        using var noLogin = await anon.GetAsync(path + "/template"); await ApiHarness.StatusAsync(noLogin, HttpStatusCode.Unauthorized);
        using var forbidden = await employee.GetAsync(path + "/template"); await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(path + "/preview", new { csv = CardCsv.Template("products") }); await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var template = await owner.GetAsync(path + "/template"); await ApiHarness.StatusAsync(template, HttpStatusCode.OK); Assert.True(template.Headers.CacheControl!.NoStore); Assert.Equal("text/csv", template.Content.Headers.ContentType!.MediaType); Assert.Equal(new byte[] { 239, 187, 191 }, (await template.Content.ReadAsByteArrayAsync())[..3]);
        var csv = Csv("products", Enumerable.Range(0, 500).Select(i => $"BULK-{i:000};Ürün {i};;Adet;Stok;10,25;20;Dahil;").ToArray());
        using var previewResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/preview", new { csv }); await ApiHarness.StatusAsync(previewResponse, HttpStatusCode.OK);
        var preview = await previewResponse.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(500, preview.GetProperty("validCount").GetInt32()); var token = preview.GetProperty("token").GetString();
        await using (var db = database.Context(tenant)) Assert.Empty(await db.Products.ToArrayAsync());
        using var missingKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/confirm", new { token }); await ApiHarness.StatusAsync(missingKey, HttpStatusCode.BadRequest);
        using var confirmNoCsrf = await owner.PostAsJsonAsync(path + "/confirm", new { token }); await ApiHarness.StatusAsync(confirmNoCsrf, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid(); using var confirmed = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/confirm", new { token }, key); await ApiHarness.StatusAsync(confirmed, HttpStatusCode.OK);
        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/confirm", new { token }, key); await ApiHarness.StatusAsync(replay, HttpStatusCode.OK); Assert.True((await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("replayed").GetBoolean());
        var ids = new List<Guid>();
        for (var offset = 0; offset < 600; offset += 100) {
            using var page = await owner.GetAsync($"/api/v1/tenants/{tenant}/products?limit=100&offset={offset}"); await ApiHarness.StatusAsync(page, HttpStatusCode.OK);
            ids.AddRange((await page.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(x => x.GetProperty("id").GetGuid()));
        }
        Assert.Equal(500, ids.Distinct().Count()); Assert.Equal(500, ids.Count);
        using var invalidOffset = await owner.GetAsync($"/api/v1/tenants/{tenant}/products?offset=-1"); await ApiHarness.StatusAsync(invalidOffset, HttpStatusCode.BadRequest);
        var other = await ApiHarness.CreateTenantAsync(owner, "Diğer"); using var foreign = await ApiHarness.SendAsync(owner, HttpMethod.Post, path.Replace(tenant.ToString(), other.ToString()) + "/confirm", new { token }, Guid.NewGuid()); await ApiHarness.StatusAsync(foreign, HttpStatusCode.BadRequest);
        await using var read = database.Context(tenant); Assert.Equal(500, await read.Products.CountAsync()); Assert.Empty(await read.StockMovements.ToArrayAsync());
    }
}
