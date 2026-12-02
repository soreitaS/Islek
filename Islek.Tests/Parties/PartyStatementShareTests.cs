using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Parties;
using Islek.Domain.Purchasing;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sharing;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Xunit;

namespace Islek.Tests.Parties;

public sealed class PartyStatementShareTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Day = new(2026, 10, 26);
    private const string InternalOpeningNote = "INTERNAL-OPENING-NOTE";

    [PostgresFact]
    public async Task Owner_api_issues_the_path_once_and_lists_and_revokes_only_the_selected_party()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client();
        using var employee = app.Client();
        using var anonymous = app.Client();
        var actor = await ApiHarness.RegisterAsync(owner);
        var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var party = await AddParty(tenant);
        var otherParty = await AddParty(tenant);
        var path = $"/api/v1/tenants/{tenant}/parties/{party}/statement-shares";
        var key = Guid.NewGuid();
        var request = new { from = Day, to = Day, days = 7 };

        using var unauthorized = await anonymous.GetAsync(path);
        await ApiHarness.StatusAsync(unauthorized, HttpStatusCode.Unauthorized);
        using var forbidden = await ApiHarness.SendAsync(employee, HttpMethod.Post, path, request, key);
        await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using var noCsrf = await owner.PostAsJsonAsync(path, request);
        await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        using var noKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, request);
        await ApiHarness.StatusAsync(noKey, HttpStatusCode.BadRequest);

        using var first = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, request, key);
        await ApiHarness.StatusAsync(first, HttpStatusCode.Created);
        Assert.True(first.Headers.CacheControl!.NoStore);
        var created = await first.Content.ReadFromJsonAsync<JsonElement>();
        var recipientPath = created.GetProperty("path").GetString()!;
        Assert.StartsWith("/e/", recipientPath);
        var token = recipientPath[3..];
        Assert.Matches("^[A-Za-z0-9_-]+$", token);
        var link = created.GetProperty("link");
        Assert.Equal(key, link.GetProperty("id").GetGuid());
        Assert.Equal(actor, link.GetProperty("createdByUserId").GetGuid());
        Assert.Equal("Active", link.GetProperty("status").GetString());
        await using (var scoped = database.Context(tenant))
        {
            var stored = await scoped.PartyStatementShareLinks.AsNoTracking().SingleAsync();
            Assert.Equal(PartyStatementShareTokens.Hash(token), stored.TokenHash);
            Assert.InRange(stored.ExpiresAtUtc - stored.CreatedAtUtc, TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(7));
        }

        using var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, request, key);
        await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, (await replay.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").ValueKind);
        using var conflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { from = Day, to = Day, days = 30 }, key);
        await ApiHarness.StatusAsync(conflict, HttpStatusCode.Conflict);
        var listing = await owner.GetStringAsync(path);
        Assert.DoesNotContain(token, listing);
        Assert.DoesNotContain("tokenHash", listing);
        using var listed = JsonDocument.Parse(listing);
        Assert.Equal(1, listed.RootElement.GetProperty("entries").GetArrayLength());

        var otherTenant = await ApiHarness.CreateTenantAsync(owner, "Diğer işletme");
        using var foreign = await owner.GetAsync($"/api/v1/tenants/{otherTenant}/parties/{party}/statement-shares");
        await ApiHarness.StatusAsync(foreign, HttpStatusCode.NotFound);
        using var wrongParty = await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"/api/v1/tenants/{tenant}/parties/{otherParty}/statement-shares/{key}");
        await ApiHarness.StatusAsync(wrongParty, HttpStatusCode.NotFound);
        using var revoked = await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"{path}/{key}");
        await ApiHarness.StatusAsync(revoked, HttpStatusCode.NoContent);
        using var revokedReplay = await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"{path}/{key}");
        await ApiHarness.StatusAsync(revokedReplay, HttpStatusCode.NoContent);
        var state = await owner.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("Revoked", state.GetProperty("entries")[0].GetProperty("status").GetString());
    }

    [PostgresFact]
    public async Task Reader_resolves_only_the_issued_token_and_rejects_expiry_and_revocation()
    {
        var seed = await database.SeedTenantAsync();
        var party = await AddParty(seed.TenantId);
        var clock = new Clock { Now = new(2026, 10, 25, 21, 30, 0, TimeSpan.Zero) };
        var protector = new EphemeralDataProtectionProvider();
        var tokens = new PartyStatementShareTokens(protector);
        var options = new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(database.AppConnectionString).Options;
        var reader = new PublicPartyStatementShareReader(options, tokens, clock);
        var key = Guid.NewGuid();
        string token;
        await using (var db = database.Context(seed.TenantId))
        {
            var shares = new PartyStatementShareService(db, tokens, clock);
            var created = await shares.CreateAsync(party, key, seed.UserId, Day.AddDays(-1), Day, 1, default);
            token = created!.Value.Token!;
            var general = Party.GeneralCustomer(seed.TenantId, "GENEL");
            db.Parties.Add(general);
            await db.SaveChangesAsync();
            Assert.Null(await shares.CreateAsync(general.Id, Guid.NewGuid(), seed.UserId, Day, Day, 1, default));
            await Assert.ThrowsAsync<ArgumentException>(() => shares.CreateAsync(party, Guid.NewGuid(), seed.UserId, Day, Day.AddDays(1), 1, default));
        }
        var scope = await reader.ResolveAsync(token);
        Assert.Equal(new PartyStatementShareScope(seed.TenantId, party, Day.AddDays(-1), Day, clock.Now.AddDays(1)), scope);
        Assert.Null(await reader.ResolveAsync(tokens.Create(seed.TenantId, key)));
        Assert.Null(await reader.ResolveAsync(new SaleShareTokens(protector).Create(seed.TenantId, key)));
        Assert.Null(new SaleShareTokens(protector).Read(token));
        Assert.Null(await reader.ResolveAsync(token[..^5]));
        await using (var unscoped = database.Context(null))
            Assert.Empty(await unscoped.PartyStatementShareLinks.IgnoreQueryFilters().ToListAsync());
        clock.Now = scope!.ExpiresAtUtc;
        Assert.Null(await reader.ResolveAsync(token));
        clock.Now = clock.Now.AddMinutes(-1);
        await using (var db = database.Context(seed.TenantId))
            Assert.True(await new PartyStatementShareService(db, tokens, clock).RevokeAsync(party, key, default));
        Assert.Null(await reader.ResolveAsync(token));
    }

    [PostgresFact]
    public async Task Concurrent_creation_returns_a_single_token_and_repeat_revocation_preserves_the_first_time()
    {
        var seed = await database.SeedTenantAsync();
        var party = await AddParty(seed.TenantId);
        var connection = new NpgsqlConnectionStringBuilder(database.AppConnectionString) { MaxPoolSize = 4 };
        var options = new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(connection.ConnectionString).Options;
        var tokens = new PartyStatementShareTokens(new EphemeralDataProtectionProvider());
        var key = Guid.NewGuid();
        await using var first = new IslekDbContext(options, new TestTenantContext(seed.TenantId));
        await using var second = new IslekDbContext(options, new TestTenantContext(seed.TenantId));
        var clock = new Clock { Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero) };
        var a = new PartyStatementShareService(first, tokens, clock);
        var b = new PartyStatementShareService(second, tokens, clock);
        var results = await Task.WhenAll(a.CreateAsync(party, key, seed.UserId, Day, Day, 7, default),
            b.CreateAsync(party, key, seed.UserId, Day, Day, 7, default));
        Assert.Single(results, x => x!.Value.Token is not null);
        var revokedAt = clock.Now;
        Assert.All(await Task.WhenAll(a.RevokeAsync(party, key, default), b.RevokeAsync(party, key, default)), x => Assert.True(x));
        clock.Now = clock.Now.AddDays(1);
        Assert.True(await a.RevokeAsync(party, key, default));
        var link = await first.PartyStatementShareLinks.AsNoTracking().SingleAsync();
        Assert.Equal(revokedAt, link.RevokedAtUtc);
    }

    [PostgresFact]
    public async Task Public_endpoint_enforces_rate_limit_cache_headers_access_logs_and_token_masking()
    {
        var logs = new LogCapture();
        using var app = new ApiHarness(database, loggerProvider: logs);
        using var owner = app.Client();
        using var employee = app.Client();
        using var anonymous = app.Client();
        await ApiHarness.RegisterAsync(owner);
        var employeeId = await ApiHarness.RegisterAsync(employee);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        await ApiHarness.AddEmployeeAsync(owner, tenant, employeeId);
        var party = await AddParty(tenant);
        var path = $"/api/v1/tenants/{tenant}/parties/{party}/statement-shares";
        var key = Guid.NewGuid();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul")).DateTime);

        using var createdResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { from = today.AddDays(-7), to = today, days = 7 }, key);
        await ApiHarness.StatusAsync(createdResponse, HttpStatusCode.Created);
        var created = await createdResponse.Content.ReadFromJsonAsync<JsonElement>();
        var recipientPath = created.GetProperty("path").GetString()!;
        var token = recipientPath[3..];

        using var granted = await anonymous.GetAsync(recipientPath);
        await ApiHarness.StatusAsync(granted, HttpStatusCode.OK);
        AssertNoStoreAndPrivacyHeaders(granted);

        using var invalid = await anonymous.GetAsync("/e/gecersiz-token-denemesi");
        await ApiHarness.StatusAsync(invalid, HttpStatusCode.NotFound);
        AssertNoStoreAndPrivacyHeaders(invalid);

        using var malformed = await anonymous.GetAsync(recipientPath + "/unrecognized?probe=mask-this-query");
        await ApiHarness.StatusAsync(malformed, HttpStatusCode.NotFound);
        AssertNoStoreAndPrivacyHeaders(malformed);

        using var revokedResponse = await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"{path}/{key}");
        await ApiHarness.StatusAsync(revokedResponse, HttpStatusCode.NoContent);

        using var revokedOpen = await anonymous.GetAsync(recipientPath);
        await ApiHarness.StatusAsync(revokedOpen, HttpStatusCode.NotFound);
        AssertNoStoreAndPrivacyHeaders(revokedOpen);

        using var employeeLogs = await employee.GetAsync($"{path}/{key}/access-logs");
        await ApiHarness.StatusAsync(employeeLogs, HttpStatusCode.Forbidden);

        var ownerLogs = await owner.GetFromJsonAsync<JsonElement>($"{path}/{key}/access-logs");
        var entries = ownerLogs.GetProperty("entries");
        Assert.Equal(2, entries.GetArrayLength());
        Assert.Equal("Revoked", entries[0].GetProperty("outcome").GetString());
        Assert.Equal("Granted", entries[1].GetProperty("outcome").GetString());
        Assert.DoesNotContain(token, ownerLogs.GetRawText());

        // Four requests were counted, including the unmatched path. The forty-first must return 429.
        for (var i = 0; i < 36; i++)
        {
            using var okOrNotFound = await anonymous.GetAsync(recipientPath);
            Assert.Equal(HttpStatusCode.NotFound, okOrNotFound.StatusCode);
        }
        using var throttled = await anonymous.GetAsync(recipientPath);
        await ApiHarness.StatusAsync(throttled, HttpStatusCode.TooManyRequests);
        AssertNoStoreAndPrivacyHeaders(throttled);
        Assert.True(throttled.Headers.RetryAfter?.Delta > TimeSpan.Zero);

        using var separateSaleBucket = await anonymous.GetAsync("/s/satis-token-denemesi");
        await ApiHarness.StatusAsync(separateSaleBucket, HttpStatusCode.NotFound);
        AssertNoStoreAndPrivacyHeaders(separateSaleBucket);

        var captured = logs.Entries.ToArray();
        Assert.Contains(captured, x => x.Contains("/e/[redacted]", StringComparison.Ordinal) && x.Contains("Granted", StringComparison.Ordinal));
        Assert.Contains(captured, x => x.Contains("/e/[redacted]", StringComparison.Ordinal) && x.Contains("Revoked", StringComparison.Ordinal));
        Assert.Contains(captured, x => x.Contains("/e/[redacted]", StringComparison.Ordinal) && x.Contains("Rate limit exceeded", StringComparison.Ordinal));
        Assert.All(captured, x => Assert.DoesNotContain(token, x, StringComparison.Ordinal));
        Assert.All(captured, x => Assert.DoesNotContain("gecersiz-token-denemesi", x, StringComparison.Ordinal));
        Assert.All(captured, x => Assert.DoesNotContain("satis-token-denemesi", x, StringComparison.Ordinal));
        Assert.All(captured, x => Assert.DoesNotContain("mask-this-query", x, StringComparison.Ordinal));
    }

    [PostgresFact]
    public async Task Public_pages_preserve_balance_and_enforce_the_date_movement_and_field_limits()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client();
        using var anonymous = app.Client();
        var actor = await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner, "Ekstre yayınlayan işletme");
        var partyId = await AddParty(tenant);
        var otherId = await AddParty(tenant);
        var path = $"/api/v1/tenants/{tenant}/parties/{partyId}/statement-shares";
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Europe/Istanbul").DateTime);
        var to = today.AddDays(-1);
        var from = to.AddDays(-365);

        await using (var db = database.Context(tenant))
        {
            var party = await db.Parties.SingleAsync(x => x.Id == partyId);
            var other = await db.Parties.SingleAsync(x => x.Id == otherId);
            AddOpening(db, party, actor, from.AddDays(-1), 1, 100);
            for (var i = 0; i < PublicStatementLimits.MaxMovements; i++)
                AddOpening(db, party, actor, to, i + 2, 101 + i, 100 + i);
            AddOpening(db, party, actor, today, 1002, 1070, 1100);
            AddOpening(db, party, actor, today.AddDays(1), 1003, 3000, 1070);
            AddOpening(db, other, actor, to, 1100, 98000, revision: 1);
            await db.SaveChangesAsync();
        }
        await using (var admin = database.Context(tenant, admin: true))
            await admin.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.party_movements SET created_at_utc = now() WHERE party_id = {partyId}");

        using var tooLong = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { from = from.AddDays(-1), to, days = 7 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(tooLong, HttpStatusCode.UnprocessableEntity);
        using var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { from, to, days = 7 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(created, HttpStatusCode.Created);
        var recipient = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;

        var first = await anonymous.GetFromJsonAsync<JsonElement>($"{recipient}?partyId={otherId}&from=2001-01-01&limit=500");
        Assert.Equal("Ekstre yayınlayan işletme", first.GetProperty("businessName").GetString());
        Assert.Equal(from, first.GetProperty("from").Deserialize<DateOnly>());
        Assert.Equal(today, first.GetProperty("today").Deserialize<DateOnly>());
        Assert.Equal(100m, first.GetProperty("openingBalance").GetDecimal());
        Assert.Equal(1100m, first.GetProperty("closingBalance").GetDecimal());
        Assert.Equal(1070m, first.GetProperty("currentBalance").GetDecimal());
        Assert.True(first.GetProperty("hasMore").GetBoolean());
        Assert.Equal(50, first.GetProperty("entries").GetArrayLength());
        Assert.DoesNotContain(InternalOpeningNote, first.GetRawText());
        Assert.Equal(new[] { "balance", "credit", "debit", "documentNumber", "operationDate", "type" },
            first.GetProperty("entries")[0].EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "businessName", "calculatedAtUtc", "closingBalance", "creditTotal", "currencyCode", "currentBalance", "debitTotal",
            "entries", "expiresAtUtc", "from", "hasMore", "openingBalance", "pageOpeningBalance", "partyName", "to", "today" },
            first.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));

        var second = await anonymous.GetFromJsonAsync<JsonElement>(recipient + "?page=2");
        var last = await anonymous.GetFromJsonAsync<JsonElement>(recipient + "?page=20");
        Assert.Equal(150m, second.GetProperty("pageOpeningBalance").GetDecimal());
        Assert.Equal(1050m, last.GetProperty("pageOpeningBalance").GetDecimal());
        Assert.Equal(50, last.GetProperty("entries").GetArrayLength());
        Assert.False(last.GetProperty("hasMore").GetBoolean());
        Assert.Equal(1100m, last.GetProperty("entries")[49].GetProperty("balance").GetDecimal());
        Assert.Empty(first.GetProperty("entries").EnumerateArray().Select(x => x.GetProperty("documentNumber").GetString())
            .Intersect(second.GetProperty("entries").EnumerateArray().Select(x => x.GetProperty("documentNumber").GetString())));
        foreach (var malformed in new[] { "0", "21", "-1", "2147483648", "1&page=2" })
        {
            using var invalid = await anonymous.GetAsync(recipient + "?page=" + malformed);
            await ApiHarness.StatusAsync(invalid, HttpStatusCode.BadRequest);
            AssertNoStoreAndPrivacyHeaders(invalid);
        }
        using var singlePage = await ApiHarness.SendAsync(owner, HttpMethod.Post,
            $"/api/v1/tenants/{tenant}/parties/{otherId}/statement-shares", new { from, to, days = 7 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(singlePage, HttpStatusCode.Created);
        var otherRecipient = (await singlePage.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString();
        using var missingPage = await anonymous.GetAsync(otherRecipient + "?page=2");
        await ApiHarness.StatusAsync(missingPage, HttpStatusCode.NotFound);
        AssertNoStoreAndPrivacyHeaders(missingPage);

        await using (var db = database.Context(tenant))
        {
            var party = await db.Parties.SingleAsync(x => x.Id == partyId);
            AddOpening(db, party, actor, to, 1004, 3001, 3000);
            await db.SaveChangesAsync();
        }
        using var overLimitRead = await anonymous.GetAsync(recipient);
        await ApiHarness.StatusAsync(overLimitRead, HttpStatusCode.UnprocessableEntity);
        AssertNoStoreAndPrivacyHeaders(overLimitRead);
        Assert.DoesNotContain("closingBalance", await overLimitRead.Content.ReadAsStringAsync());
        using var overLimitCreate = await ApiHarness.SendAsync(owner, HttpMethod.Post, path, new { from, to, days = 7 }, Guid.NewGuid());
        await ApiHarness.StatusAsync(overLimitCreate, HttpStatusCode.UnprocessableEntity);
        Assert.Single((await owner.GetFromJsonAsync<JsonElement>(path)).GetProperty("entries").EnumerateArray());
    }

    [PostgresFact]
    public async Task Recipient_http_denies_at_exact_expiry_and_after_revocation_without_currency_or_cached_body()
    {
        var clock = new Clock { Now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()) };
        var issuedAt = clock.Now;
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(issuedAt, "Europe/Istanbul").DateTime);
        using var app = new ApiHarness(database) { Clock = clock };
        using var owner = app.Client();
        using var recipient = app.Client();
        var actor = await ApiHarness.RegisterAsync(owner);
        var tenant = await ApiHarness.CreateTenantAsync(owner, "EXPIRY-BUSINESS-MARKER");
        var partyId = await AddParty(tenant);
        await using (var db = database.Context(tenant))
        {
            var party = await db.Parties.SingleAsync(x => x.Id == partyId);
            AddOpening(db, party, actor, day, 1, 9512);
            await db.SaveChangesAsync();
        }

        var management = $"/api/v1/tenants/{tenant}/parties/{partyId}/statement-shares";
        var expiringId = Guid.NewGuid();
        var revokedId = Guid.NewGuid();
        var expiring = await IssueLink(owner, management, day, expiringId, days: 1);
        var revoked = await IssueLink(owner, management, day, revokedId, days: 7);
        using (var beforeRevoke = await OpenShare(recipient, revoked, "text/html"))
        {
            await ApiHarness.StatusAsync(beforeRevoke, HttpStatusCode.OK);
            Assert.Contains("EXPIRY-BUSINESS-MARKER", await beforeRevoke.Content.ReadAsStringAsync());
        }

        using var revokedResponse = await ApiHarness.SendAsync(owner, HttpMethod.Delete, $"{management}/{revokedId}");
        await ApiHarness.StatusAsync(revokedResponse, HttpStatusCode.NoContent);
        using (var immediatelyRevoked = await OpenShare(recipient, revoked, "text/html"))
        {
            await ApiHarness.StatusAsync(immediatelyRevoked, HttpStatusCode.NotFound);
            AssertNoStoreAndPrivacyHeaders(immediatelyRevoked);
        }

        var expires = issuedAt.AddDays(1);
        clock.Now = expires.AddTicks(-10);
        using (var lastValid = await OpenShare(recipient, expiring, "application/json"))
        {
            await ApiHarness.StatusAsync(lastValid, HttpStatusCode.OK);
            AssertNoStoreAndPrivacyHeaders(lastValid);
            var body = await lastValid.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(expires, body.GetProperty("expiresAtUtc").GetDateTimeOffset());
            Assert.Equal(9512, body.GetProperty("closingBalance").GetDecimal());
        }
        clock.Now = expires;
        foreach (var accept in new[] { "application/json", "text/html" })
        {
            using var unknown = await OpenShare(recipient, "/e/invalid-expiry-probe", accept);
            var genericBody = await unknown.Content.ReadAsStringAsync();
            await ApiHarness.StatusAsync(unknown, HttpStatusCode.NotFound);
            foreach (var path in new[] { expiring, revoked })
            {
                using var denied = await OpenShare(recipient, path + "?page=2", accept, issuedAt);
                await ApiHarness.StatusAsync(denied, HttpStatusCode.NotFound);
                AssertNoStoreAndPrivacyHeaders(denied);
                Assert.Null(denied.Headers.ETag);
                Assert.Equal(genericBody, await denied.Content.ReadAsStringAsync());
                Assert.DoesNotContain(path[3..], genericBody, StringComparison.Ordinal);
            }
        }
        await using var audit = database.Context(tenant);
        Assert.Equal(2, await audit.PartyStatementShareAccessLogs.CountAsync(x => x.ShareLinkId == expiringId && x.Outcome == "Expired"));
        Assert.Equal(3, await audit.PartyStatementShareAccessLogs.CountAsync(x => x.ShareLinkId == revokedId && x.Outcome == "Revoked"));
    }

    [PostgresFact]
    public async Task Recipient_json_and_html_share_only_the_token_party_and_omit_internal_commercial_data()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client();
        using var otherOwner = app.Client();
        using var anonymous = app.Client();
        var actor = await ApiHarness.RegisterAsync(owner);
        var otherActor = await ApiHarness.RegisterAsync(otherOwner);
        var tenant = await ApiHarness.CreateTenantAsync(owner, "SHARED-BUSINESS");
        var otherTenant = await ApiHarness.CreateTenantAsync(otherOwner, "FOREIGN-BUSINESS-PRIVATE");
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Europe/Istanbul").DateTime);
        var from = day.AddDays(-2);
        var to = day.AddDays(-1);
        const string displayName = "Visible <b>Customer</b>";
        var partyId = await SeedDisclosureParty(tenant, displayName, "SHARED-PARTY-CODE");
        var otherPartyId = await SeedDisclosureParty(tenant, "OTHER-PARTY-PRIVATE", "OTHER-PARTY-CODE");
        var foreignPartyId = await SeedDisclosureParty(otherTenant, displayName, "FOREIGN-PARTY-CODE");
        var tenantPath = $"/api/v1/tenants/{tenant}";
        var management = $"{tenantPath}/parties/{partyId}/statement-shares";
        var shareId = Guid.NewGuid();

        await using (var db = database.Context(tenant))
        {
            AddOpening(db, await db.Parties.SingleAsync(x => x.Id == partyId), actor, from.AddDays(-1), 121, 120);
            AddOpening(db, await db.Parties.SingleAsync(x => x.Id == otherPartyId), actor, from, 122, 77777);
            await db.SaveChangesAsync();
        }
        await using (var db = database.Context(otherTenant))
        {
            AddOpening(db, await db.Parties.SingleAsync(x => x.Id == foreignPartyId), otherActor, from, 123, 88888);
            await db.SaveChangesAsync();
        }

        using var productResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, tenantPath + "/products", new
        {
            sku = "PRIVATE-COST-SKU", name = "PRIVATE-COST-PRODUCT", kind = "Stock", unitPrice = 2000, taxRate = 0,
            priceMode = "TaxInclusive", initialStockQuantity = 2, initialUnitCost = 731.43m, initialStockDate = from
        });
        await ApiHarness.StatusAsync(productResponse, HttpStatusCode.Created);
        var productId = (await productResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var saleResponse = await ApiHarness.SendAsync(owner, HttpMethod.Post, tenantPath + "/sales", new
        {
            customerId = partyId, operationDate = from, reference = "PRIVATE-SALE-REFERENCE",
            lines = new[] { new { productId, quantity = 1, unitPrice = 2000, taxRate = 0, priceMode = "TaxInclusive" } }
        }, Guid.NewGuid());
        await ApiHarness.StatusAsync(saleResponse, HttpStatusCode.Created);
        var sale = await saleResponse.Content.ReadFromJsonAsync<JsonElement>();
        var saleId = sale.GetProperty("id").GetGuid();
        var saleNumber = sale.GetProperty("number").GetString()!;
        var accountId = await TestFinancialAccounts.EnsureApiAsync(owner, tenant, "Bank");
        using var paid = await ApiHarness.SendAsync(owner, HttpMethod.Post, tenantPath + $"/sales/{saleId}/payments",
            new { amount = 90, method = "Bank", accountId, operationDate = day, reference = "PRIVATE-PAYMENT-REFERENCE" }, Guid.NewGuid());
        await ApiHarness.StatusAsync(paid, HttpStatusCode.Created);
        var paidNumber = (await paid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("number").GetString()!;
        var link = await IssueLink(owner, management, to, shareId, from: from);

        using var unauthorized = await otherOwner.GetAsync($"{management}/{shareId}/access-logs");
        await ApiHarness.StatusAsync(unauthorized, HttpStatusCode.Forbidden);
        var forgedManagement = $"/api/v1/tenants/{otherTenant}/parties/{foreignPartyId}/statement-shares/{shareId}";
        using var isolatedLogs = await otherOwner.GetAsync(forgedManagement + "/access-logs");
        await ApiHarness.StatusAsync(isolatedLogs, HttpStatusCode.NotFound);
        using var isolatedRevoke = await ApiHarness.SendAsync(otherOwner, HttpMethod.Delete, forgedManagement);
        await ApiHarness.StatusAsync(isolatedRevoke, HttpStatusCode.NotFound);

        var tampered = $"{link}?tenantId={otherTenant}&partyId={foreignPartyId}&from=2001-01-01&to=2099-01-01";
        foreach (var accept in new[] { "application/json", "text/html" })
        {
            using var opened = await OpenShare(anonymous, tampered, accept);
            await ApiHarness.StatusAsync(opened, HttpStatusCode.OK);
            AssertNoStoreAndPrivacyHeaders(opened);
            var text = await opened.Content.ReadAsStringAsync();
            Assert.Contains("SHARED-BUSINESS", text);
            Assert.Contains(saleNumber, text);
            foreach (var secret in new[] { "FOREIGN-BUSINESS-PRIVATE", "OTHER-PARTY-PRIVATE", "SHARED-PARTY-CODE", "PRIVATE-COST-", "731.43", "731,43",
                         "1.268,57", "1268.57", "PRIVATE-SALE-REFERENCE", "PRIVATE-PAYMENT-REFERENCE", InternalOpeningNote,
                         "5559123456", "private@example.test", "77777", "88888", paidNumber, link[3..], shareId.ToString(), partyId.ToString(),
                         tenant.ToString(), otherTenant.ToString(), foreignPartyId.ToString(), actor.ToString(), productId.ToString(),
                         accountId.ToString(), saleId.ToString() })
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            if (accept == "text/html")
            {
                Assert.Contains("Visible &lt;b&gt;Customer&lt;/b&gt;", text);
                Assert.Contains("2.120,00 TL", text);
                Assert.Contains("2.030,00 TL", text);
            }
            else
            {
                using var json = JsonDocument.Parse(text);
                var data = json.RootElement;
                Assert.Equal(displayName, data.GetProperty("partyName").GetString());
                Assert.Equal(120, data.GetProperty("openingBalance").GetDecimal());
                Assert.Equal(2120, data.GetProperty("closingBalance").GetDecimal());
                Assert.Equal(2030, data.GetProperty("currentBalance").GetDecimal());
                Assert.Single(data.GetProperty("entries").EnumerateArray());
            }
        }

        await using var wrongScope = database.Context(otherTenant);
        Assert.Empty(await wrongScope.PartyStatementShareLinks.IgnoreQueryFilters().Where(x => x.Id == shareId).ToListAsync());
        Assert.Empty(await wrongScope.PartyStatementShareAccessLogs.IgnoreQueryFilters().Where(x => x.ShareLinkId == shareId).ToListAsync());
    }

    private async Task<Guid> SeedDisclosureParty(Guid tenant, string name, string code)
    {
        await using var db = database.Context(tenant);
        var id = Guid.NewGuid();
        db.Parties.Add(new Party(id, tenant, code, name, true, false, "+905559123456", "private@example.test"));
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<string> IssueLink(HttpClient owner, string management, DateOnly to, Guid key, int days = 7, DateOnly? from = null)
    {
        using var response = await ApiHarness.SendAsync(owner, HttpMethod.Post, management, new { from = from ?? to, to, days }, key);
        await ApiHarness.StatusAsync(response, HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;
    }

    private static async Task<HttpResponseMessage> OpenShare(HttpClient client, string path, string accept, DateTimeOffset? ifModifiedSince = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        request.Headers.IfModifiedSince = ifModifiedSince;
        return await client.SendAsync(request);
    }

    private static void AddOpening(IslekDbContext db, Party party, Guid actor, DateOnly date, int sequence, decimal balance,
        decimal previous = 0, int? revision = null)
    {
        var opening = new PartyOpeningBalance(Guid.NewGuid(), party, PartyBalanceSide.Customer, balance, previous, date,
            revision ?? sequence, sequence, InternalOpeningNote, "hash", actor, "İç kullanıcı");
        db.PartyOpeningBalances.Add(opening);
        db.PartyMovements.Add(new PartyMovement(opening));
    }

    [PostgresFact]
    public async Task Access_logs_record_expired_and_rejected_attempts_and_are_append_only()
    {
        var seed = await database.SeedTenantAsync();
        var party = await AddParty(seed.TenantId);
        var clock = new Clock { Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero) };
        var tokens = new PartyStatementShareTokens(new EphemeralDataProtectionProvider());
        var options = new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(database.AppConnectionString).Options;
        var reader = new PublicPartyStatementShareReader(options, tokens, clock);
        var key = Guid.NewGuid();
        string token;
        await using (var db = database.Context(seed.TenantId))
        {
            var created = await new PartyStatementShareService(db, tokens, clock).CreateAsync(party, key, seed.UserId, Day, Day, 1, default);
            token = created!.Value.Token!;
        }

        var mismatchedToken = tokens.Create(seed.TenantId, key);
        Assert.Equal("Rejected", (await reader.ResolveWithOutcomeAsync(mismatchedToken, "127.0.0.1")).Outcome);
        clock.Now = clock.Now.AddDays(1);
        Assert.Equal("Expired", (await reader.ResolveWithOutcomeAsync(token, "127.0.0.1")).Outcome);

        await using (var db = database.Context(seed.TenantId))
        {
            var logs = await db.PartyStatementShareAccessLogs.OrderBy(x => x.AccessedAtUtc).ToListAsync();
            Assert.Equal(["Rejected", "Expired"], logs.Select(x => x.Outcome).ToArray());
            db.PartyStatementShareAccessLogs.Remove(logs[0]);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }

    private static void AssertNoStoreAndPrivacyHeaders(HttpResponseMessage response)
    {
        Assert.NotNull(response.Headers.CacheControl);
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.True(response.Headers.CacheControl.NoCache);
        Assert.True(response.Headers.TryGetValues("Pragma", out var pragma) && pragma.Contains("no-cache"));
        Assert.True(response.Headers.TryGetValues("Referrer-Policy", out var referrer) && referrer.Contains("no-referrer"));
        Assert.True(response.Headers.TryGetValues("X-Robots-Tag", out var robots) && robots.Contains("noindex, nofollow, noarchive"));
    }

    private sealed class LogCapture : ILoggerProvider, ISupportExternalScope
    {
        private IExternalScopeProvider scopes = new LoggerExternalScopeProvider();
        public ConcurrentQueue<string> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this, categoryName);
        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => scopes = scopeProvider;
        public void Dispose() { }

        private sealed class CaptureLogger(LogCapture capture, string categoryName) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                capture.Entries.Enqueue($"{categoryName}: {formatter(state, exception)}");
                capture.scopes.ForEachScope((scope, entries) => entries.Enqueue(scope?.ToString() ?? ""), capture.Entries);
            }
        }
    }

    private async Task<Guid> AddParty(Guid tenant)
    {
        await using var db = database.Context(tenant);
        var id = Guid.NewGuid();
        db.Parties.Add(new Party(id, tenant, id.ToString("N"), "Ekstre carisi", true, false));
        await db.SaveChangesAsync();
        return id;
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
