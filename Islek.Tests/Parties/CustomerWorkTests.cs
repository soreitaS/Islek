using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Parties;

public sealed class CustomerWorkTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Day = new(2026, 11, 4);
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero); }
    private static ContactInput Contact(int hour = 9, ContactOutcome outcome = ContactOutcome.Reached) => new($"2026-11-04T{hour:D2}:00:00+03:00", ContactChannel.Phone, outcome, " Kısmi ödeme için görüşüldü ");
    private static PromiseInput Create(decimal amount = 200) => new(PromiseAction.Created, null, 0, "İlk söz", amount, Day.AddDays(2));
    private async Task<(SeededTenant Seed, Guid Customer, Guid Opening)> Seed()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId); var customer = (await db.Parties.SingleAsync()).Id;
        var opening = (await new PartyOpeningService(db, new Clock()).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, 500, Day.AddDays(-10), 0, "Devir")))!.Value.Entry.Id;
        return (seed, customer, opening);
    }
    private static Guid PromiseId(JsonElement result) => result.GetProperty("promise").GetProperty("id").GetGuid();

    [PostgresFact]
    public async Task Combined_commands_keep_revision_history_replacement_links_and_follow_up_completion_without_financial_writes()
    {
        var (seed, customer, _) = await Seed(); await using var db = database.Context(seed.TenantId);
        var service = new CustomerWorkService(db, new Clock());
        var first = await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(), Create(),
            new(FollowUpCommand.Plan, null, 0, "Tekrar ara", Day.AddDays(3), FollowUpAction.Call, "Teyit için ara")));
        var id = PromiseId(first.Result); var state = await service.ReadAsync(customer, seed.UserId);
        Assert.Equal(1, state.WorkVersion); Assert.Equal(6, Assert.Single(state.Contacts).ContactedAtUtc.Hour);
        Assert.Equal("Kısmi ödeme için görüşüldü", state.Contacts[0].Note);
        Assert.Equal(200, state.ActivePromise!.Current.Amount); Assert.Equal(500, state.ActivePromise.CustomerReceivableAtRecord);
        var followId = state.OpenFollowUp!.Id;
        Assert.Equal(id, state.OpenFollowUp.PromiseId); Assert.Equal(state.Contacts[0].Id, state.OpenFollowUp.ContactId);
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, Promise: new(PromiseAction.Corrected, id, 1, "Tutar yanlış yazılmış", 150, Day.AddDays(2))));
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(2, Contact(10),
            new(PromiseAction.Rescheduled, id, 2, "Yeni görüşmeyle ertelendi", 150, Day.AddDays(5)),
            new(FollowUpCommand.Change, followId, 1, "Takip gününü güncelle", Day.AddDays(6), FollowUpAction.Call, "Yeni söz için ara")));
        var history = await service.HistoryAsync(customer, id, seed.UserId, limit: 1);
        Assert.Equal(3, history.TotalCount); Assert.True(history.HasMore);
        var latest = Assert.Single(history.Entries); Assert.Equal(PromiseAction.Rescheduled, latest.Action);
        Assert.Equal(150, latest.PreviousAmount); Assert.Equal(Day.AddDays(2), latest.PreviousPromisedFor);
        var replaced = await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(3, Contact(11),
            new(PromiseAction.Superseded, id, 3, "Yeni taahhüt", 100, Day.AddDays(8))));
        var nextId = PromiseId(replaced.Result); Assert.NotEqual(id, nextId);
        var old = (await service.HistoryAsync(customer, id, seed.UserId)).Entries[0];
        Assert.Equal(PromiseStatus.Superseded, old.Status); Assert.Equal(nextId, old.ReplacedByPromiseId);
        state = await service.ReadAsync(customer, seed.UserId);
        Assert.Equal(id, state.ActivePromise!.ReplacesPromiseId); Assert.Equal(nextId, state.ActivePromise.Id);
        var promises = await service.PromisesAsync(customer, seed.UserId, limit: 1);
        Assert.Equal(2, promises.TotalCount); Assert.True(promises.HasMore); Assert.Equal(nextId, Assert.Single(promises.Entries).Id);
        Assert.Equal(id, state.OpenFollowUp!.PromiseId); // No automatic rewrite of the old follow-up.
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(4, FollowUp:
            new(FollowUpCommand.Complete, followId, 2, "İş tamamlandı", Outcome: FollowUpOutcome.Contacted, CompletionNote: "Görüşüldü")));
        state = await service.ReadAsync(customer, seed.UserId); Assert.Null(state.OpenFollowUp);
        Assert.Equal(PromiseStatus.Active, state.ActivePromise!.Current.Status); Assert.Equal(100, state.ActivePromise.Current.Amount);
        Assert.Equal(3, state.ContactCount);
        Assert.NotNull(Assert.Single((await service.FollowUpsAsync(customer, seed.UserId)).Entries).CompletedAtUtc);
        Assert.Single(await db.PartyMovements.ToListAsync()); Assert.Empty(await db.CustomerCollections.ToListAsync());
        Assert.Empty(await db.AccountMovements.Where(x => x.Source != "Opening").ToListAsync()); Assert.Empty(await db.SaleDueDateChanges.ToListAsync());
        Assert.Equal(500, await db.PartyMovements.SumAsync(x => x.Amount));
    }

    [PostgresFact]
    public async Task Replay_returns_original_result_after_later_changes_but_changed_key_payload_and_stale_versions_conflict()
    {
        var (seed, customer, _) = await Seed(); await using var db = database.Context(seed.TenantId);
        var service = new CustomerWorkService(db, new Clock()); var key = Guid.NewGuid(); var input = new CustomerWorkInput(0, Contact(), Create());
        var created = await service.PostAsync(customer, key, seed.UserId, input); var id = PromiseId(created.Result);
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, Promise: new(PromiseAction.Closed, id, 1, "Takipten çıkar")));
        var replay = await service.PostAsync(customer, key, seed.UserId, input with { Contact = Contact() with { ContactedAt = "2026-11-04T06:00:00Z", Note = "Kısmi ödeme için görüşüldü" }, Promise = Create(200.00m) });
        Assert.True(replay.Replayed); Assert.True(JsonElement.DeepEquals(created.Result, replay.Result));
        Assert.Equal(1, replay.Result.GetProperty("workVersion").GetInt32());
        Assert.Null((await service.ReadAsync(customer, seed.UserId)).ActivePromise);
        await Assert.ThrowsAsync<CustomerWorkKeyConflictException>(() => service.PostAsync(customer, key, seed.UserId, input with { Promise = Create(100) }));
        await Assert.ThrowsAsync<CustomerWorkChangedException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact())));
        await Assert.ThrowsAsync<CustomerWorkChangedException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(2, Promise: new(PromiseAction.Rescheduled, id, 2, "Terminal söz", 200, Day.AddDays(3)), Contact: Contact(12))));
        Assert.Equal(2, await db.CustomerWorkCommands.CountAsync()); Assert.Single(await db.CustomerContacts.ToListAsync());
    }

    [PostgresFact]
    public async Task Failed_combined_or_replacement_command_rolls_back_contacts_headers_history_and_command_keys()
    {
        var (seed, customer, _) = await Seed(); await using var db = database.Context(seed.TenantId);
        var service = new CustomerWorkService(db, new Clock());
        var result = await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(), Create())); var id = PromiseId(result.Result);
        // Replacement has already released the unique active slot internally when the invalid follow-up is checked.
        var rejected = Guid.NewGuid();
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, rejected, seed.UserId, new(1, Contact(10),
            new(PromiseAction.Superseded, id, 1, "Yeni taahhüt", 100, Day.AddDays(3)),
            new(FollowUpCommand.Plan, null, 0, "Geçersiz takip", Day.AddDays(-10), FollowUpAction.Call, "Ara"))));
        var state = await service.ReadAsync(customer, seed.UserId); Assert.Equal(1, state.WorkVersion); Assert.Equal(id, state.ActivePromise!.Id);
        Assert.Equal(1, state.ContactCount); Assert.Single((await service.HistoryAsync(customer, id, seed.UserId)).Entries);
        Assert.Single(await db.CustomerPaymentPromises.ToListAsync()); Assert.Single(await db.CustomerWorkCommands.ToListAsync());
        Assert.Empty(await db.CustomerFollowUps.ToListAsync());
        // A rejected request has not consumed its idempotency key.
        await service.PostAsync(customer, rejected, seed.UserId, new(1, Contact(10)));
        Assert.Equal(2, (await service.ReadAsync(customer, seed.UserId)).WorkVersion);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(2,
            Contact(11, ContactOutcome.NoAnswer), new(PromiseAction.Rescheduled, id, 1, "Yeni görüşme", 100, Day.AddDays(3)))));
        Assert.Equal(2, await db.CustomerContacts.CountAsync());
    }

    [PostgresFact]
    public async Task Validation_respects_offset_dates_amounts_current_debt_and_retains_original_promise_amount_on_date_only_change()
    {
        var (seed, customer, opening) = await Seed(); await using var db = database.Context(seed.TenantId);
        var service = new CustomerWorkService(db, new Clock());
        foreach (var contact in new[] { Contact() with { ContactedAt = "2026-11-04T06:00:00" }, Contact() with { ContactedAt = "2026-11-05T06:00:00Z" }, Contact() with { Note = " " }, Contact() with { Channel = (ContactChannel)999 } })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, contact)));
        foreach (var promise in new[] { Create(501), Create(0), Create(1.001m), Create(0.0000000000000000000000000001m), Create() with { PromisedFor = Day.AddDays(-1) } })
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(), promise)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(outcome: ContactOutcome.NoAnswer), Create())));
        var first = await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(), Create(400))); var id = PromiseId(first.Result);
        await new CustomerCollectionService(db).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash), 300, PaymentMethod.Cash, Day, [new(CollectionTarget.Opening, opening, 300)]));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(1, Promise: new(PromiseAction.Corrected, id, 1, "Tutar değiştir", 300, Day.AddDays(2)))));
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, Contact(10), new(PromiseAction.Rescheduled, id, 1, "Günü ertele", 400, Day.AddDays(3))));
        var state = await service.ReadAsync(customer, seed.UserId); Assert.Equal(400, state.ActivePromise!.Current.Amount);
        Assert.Equal(200, state.ActivePromise.Current.CustomerReceivableAtChange); Assert.Equal(500, state.ActivePromise.CustomerReceivableAtRecord);
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(2, Promise: new(PromiseAction.Corrected, id, 2, "Değişiklik yok", 400, Day.AddDays(3)))));
    }

    [PostgresFact]
    public async Task Concurrent_requests_with_same_version_accept_only_one_and_same_key_retries_accept_one_command()
    {
        var (seed, customer, _) = await Seed();
        var secondOwner = Guid.NewGuid();
        await using (var admin = database.Context(seed.TenantId, admin: true))
        {
            admin.Users.Add(new UserAccount(secondOwner, "İkinci işletme sahibi"));
            admin.Memberships.Add(new TenantMembership(Guid.NewGuid(), seed.TenantId, secondOwner, MembershipRole.Owner));
            await admin.SaveChangesAsync();
        }
        async Task<string> Write(Guid actor, Guid key, CustomerWorkInput input)
        {
            await using var db = database.Context(seed.TenantId, admin: true); // Separate physical connections.
            try { var result = await new CustomerWorkService(db, new Clock()).PostAsync(customer, key, actor, input); return result.Replayed ? "replayed" : "created"; }
            catch (CustomerWorkChangedException) { return "stale"; }
        }
        await Write(seed.UserId, Guid.NewGuid(), new(0, Contact(), Create()));
        Guid promiseId;
        await using (var db = database.Context(seed.TenantId)) promiseId = (await db.CustomerPaymentPromises.SingleAsync()).Id;
        var first = await Task.WhenAll(
            Write(seed.UserId, Guid.NewGuid(), new(1, Promise: new(PromiseAction.Corrected, promiseId, 1, "Birinci düzeltme", 210, Day))),
            Write(secondOwner, Guid.NewGuid(), new(1, Promise: new(PromiseAction.Corrected, promiseId, 1, "İkinci düzeltme", 220, Day))));
        Assert.Equal(new[] { "created", "stale" }, first.Order().ToArray());
        var winner = first[0] == "created" ? seed.UserId : secondOwner;
        await using (var db = database.Context(seed.TenantId))
        {
            var saved = await db.CustomerPromiseRevisions.SingleAsync(x => x.PromiseId == promiseId && x.Revision == 2);
            Assert.Equal(winner, saved.CreatedByUserId);
            Assert.Equal(winner == seed.UserId ? 210 : 220, saved.Amount);
        }
        var key = Guid.NewGuid();
        var input = new CustomerWorkInput(2, Contact(11), new(PromiseAction.Rescheduled, promiseId, 2, "Yeni görüşme", 200, Day.AddDays(3)));
        var second = await Task.WhenAll(Write(winner, key, input), Write(winner, key, input));
        Assert.Equal(new[] { "created", "replayed" }, second.Order().ToArray());
        await using var read = database.Context(seed.TenantId);
        Assert.Equal(3, await read.CustomerWorkCommands.CountAsync()); Assert.Equal(2, await read.CustomerContacts.CountAsync());
        Assert.Single(await read.CustomerPaymentPromises.ToListAsync());
    }

    [PostgresFact]
    public async Task Tenant_RLS_and_immutable_history_hold_even_without_EF_filters_or_with_admin_updates()
    {
        var (seed, customer, _) = await Seed(); Guid promise;
        await using (var db = database.Context(seed.TenantId))
        { promise = PromiseId((await new CustomerWorkService(db, new Clock()).PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(), Create()))).Result); }
        var foreign = await database.SeedTenantAsync();
        await using (var db = database.Context(foreign.TenantId))
        {
            Assert.Empty(await db.CustomerContacts.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await db.CustomerWorkCommands.IgnoreQueryFilters().ToListAsync());
            Assert.Empty(await db.CustomerPaymentPromises.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await db.CustomerPromiseRevisions.IgnoreQueryFilters().ToListAsync());
            Assert.Empty(await db.CustomerWorkStates.IgnoreQueryFilters().ToListAsync()); Assert.Empty(await db.CustomerFollowUps.IgnoreQueryFilters().ToListAsync());
            await Assert.ThrowsAsync<KeyNotFoundException>(() => new CustomerWorkService(db, new Clock()).ReadAsync(customer, foreign.UserId));
        }
        await using (var db = database.Context(null)) Assert.Empty(await db.CustomerPromiseRevisions.IgnoreQueryFilters().ToListAsync());
        await using (var db = database.Context(seed.TenantId, admin: true))
        {
            var immutable = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.customer_promise_revisions SET reason = 'Tamper' WHERE promise_id = {promise}"));
            Assert.Equal("55000", immutable.SqlState);
            var head = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.customer_payment_promises SET current_revision = 7 WHERE id = {promise}"));
            Assert.Equal("23514", head.SqlState);
        }
    }

    [PostgresFact]
    public async Task API_enforces_owner_csrf_key_version_payload_and_route_tenant_with_no_store()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var worker = app.Client(); using var anonymous = app.Client();
        var actor = await ApiHarness.RegisterAsync(owner); var employee = await ApiHarness.RegisterAsync(worker);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var membership = await ApiHarness.AddEmployeeAsync(owner, tenant, employee);
        var customer = Guid.NewGuid(); await using (var db = database.Context(tenant))
        { db.Parties.Add(new Party(customer, tenant, "WORK", "Takip müşterisi", true, false)); await db.SaveChangesAsync(); }
        var path = $"/api/v1/tenants/{tenant}/parties/{customer}/collection-work";
        var payload = new { expectedVersion = 0, contact = new { contactedAt = "2026-01-01T12:00:00Z", channel = "Phone", outcome = "NoAnswer", note = "Arandı" } };
        using (var empty = await owner.GetAsync(path))
        { await ApiHarness.StatusAsync(empty, HttpStatusCode.OK); Assert.True(empty.Headers.CacheControl!.NoStore); }
        using (var reminder = await owner.GetAsync(path + "/reminder"))
        {
            await ApiHarness.StatusAsync(reminder, HttpStatusCode.OK);
            Assert.True(reminder.Headers.CacheControl!.NoStore);
            var body = await reminder.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(0, body.GetProperty("receivable").GetDecimal());
            Assert.Equal(JsonValueKind.Null, body.GetProperty("message").ValueKind);
        }
        using (var missingKey = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/commands", payload)) await ApiHarness.StatusAsync(missingKey, HttpStatusCode.BadRequest);
        using (var noCsrf = await owner.PostAsJsonAsync(path + "/commands", payload)) await ApiHarness.StatusAsync(noCsrf, HttpStatusCode.BadRequest);
        var key = Guid.NewGuid();
        using (var created = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/commands", payload, key))
        { await ApiHarness.StatusAsync(created, HttpStatusCode.Created); Assert.True(created.Headers.CacheControl!.NoStore); }
        using (var replay = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/commands", payload, key)) await ApiHarness.StatusAsync(replay, HttpStatusCode.OK);
        using (var missingVersion = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/commands", new { contact = payload.contact }, Guid.NewGuid()))
            await ApiHarness.StatusAsync(missingVersion, HttpStatusCode.BadRequest);
        using (var keyConflict = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/commands", new { expectedVersion = 1, contact = payload.contact }, key))
        { await ApiHarness.StatusAsync(keyConflict, HttpStatusCode.Conflict); Assert.Contains("customer_work_key_conflict", await keyConflict.Content.ReadAsStringAsync()); }
        using (var stale = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/commands", payload, Guid.NewGuid()))
        { await ApiHarness.StatusAsync(stale, HttpStatusCode.Conflict); Assert.Contains("customer_work_changed", await stale.Content.ReadAsStringAsync()); }
        foreach (var client in new[] { worker, anonymous })
        {
            var status = client == worker ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized;
            using var read = await client.GetAsync(path); await ApiHarness.StatusAsync(read, status); Assert.True(read.Headers.CacheControl!.NoStore);
            using var reminder = await client.GetAsync(path + "/reminder"); await ApiHarness.StatusAsync(reminder, status);
            using var write = await ApiHarness.SendAsync(client, HttpMethod.Post, path + "/commands", payload, Guid.NewGuid()); await ApiHarness.StatusAsync(write, status);
        }
        await using (var db = database.Context(tenant))
        { var member = await db.Memberships.SingleAsync(x => x.Id == membership); member.ConfigureSalesAccess(MembershipRole.Cashier, true, true, true, true, true, 100); await db.SaveChangesAsync(); }
        using (var cashier = await worker.GetAsync(path)) await ApiHarness.StatusAsync(cashier, HttpStatusCode.Forbidden);
        var foreign = await ApiHarness.CreateTenantAsync(worker);
        using (var route = await owner.GetAsync($"/api/v1/tenants/{foreign}/parties/{customer}/collection-work")) await ApiHarness.StatusAsync(route, HttpStatusCode.Forbidden);
        using (var route = await owner.GetAsync($"/api/v1/tenants/{foreign}/parties/{customer}/collection-work/reminder"))
            await ApiHarness.StatusAsync(route, HttpStatusCode.Forbidden);
        using (var missing = await owner.GetAsync($"/api/v1/tenants/{tenant}/parties/{Guid.NewGuid()}/collection-work")) await ApiHarness.StatusAsync(missing, HttpStatusCode.NotFound);
        await using (var db = database.Context(tenant, admin: true))
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET role = 'Employee' WHERE tenant_id = {tenant} AND user_id = {actor}");
        using var revoked = await ApiHarness.SendAsync(owner, HttpMethod.Post, path + "/commands", payload, key);
        await ApiHarness.StatusAsync(revoked, HttpStatusCode.Forbidden); // Even replay needs current authorization.
    }

    [PostgresFact]
    public async Task Reminder_open_request_and_manual_reports_are_idempotent_and_never_assert_provider_delivery()
    {
        using var app = new ApiHarness(database);
        using var owner = app.Client();
        using var worker = app.Client();
        await ApiHarness.RegisterAsync(owner);
        var employee = await ApiHarness.RegisterAsync(worker);
        var tenant = await ApiHarness.CreateTenantAsync(owner);
        await ApiHarness.AddEmployeeAsync(owner, tenant, employee);
        var customer = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using (var db = database.Context(tenant))
        {
            db.Parties.AddRange(new Party(customer, tenant, "REM-A", "Müşteri A", true, false),
                new Party(other, tenant, "REM-B", "Müşteri B", true, false));
            await db.SaveChangesAsync();
        }

        string Path(Guid party) => $"/api/v1/tenants/{tenant}/parties/{party}/collection-work/reminder-attempts";
        var path = Path(customer);
        var id = Guid.NewGuid();
        async Task<JsonElement> Record(string activity, Guid attemptId)
        {
            using var response = await ApiHarness.SendAsync(owner, HttpMethod.Put, $"{path}/{attemptId}", new { activity });
            await ApiHarness.StatusAsync(response, HttpStatusCode.OK);
            Assert.True(response.Headers.CacheControl!.NoStore);
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }

        var opened = await Record("WhatsAppOpenRequested", id);
        Assert.Equal(JsonValueKind.String, opened.GetProperty("openRequestedAtUtc").ValueKind);
        Assert.Equal(JsonValueKind.Null, opened.GetProperty("userReportedSentAtUtc").ValueKind);
        Assert.Equal("Unavailable", opened.GetProperty("providerDeliveryStatus").GetString());
        Assert.True(JsonElement.DeepEquals(opened, await Record("WhatsAppOpenRequested", id)));
        var sent = await Record("UserReportedSent", id);
        Assert.Equal(opened.GetProperty("openRequestedAtUtc").GetString(), sent.GetProperty("openRequestedAtUtc").GetString());
        Assert.Equal(JsonValueKind.String, sent.GetProperty("userReportedSentAtUtc").ValueKind);
        Assert.Equal("Unavailable", sent.GetProperty("providerDeliveryStatus").GetString());
        Assert.True(JsonElement.DeepEquals(sent, await Record("UserReportedSent", id)));
        var manual = await Record("UserReportedSent", Guid.NewGuid());
        Assert.Equal(JsonValueKind.Null, manual.GetProperty("openRequestedAtUtc").ValueKind);

        using (var forgery = await ApiHarness.SendAsync(owner, HttpMethod.Put, $"{path}/{id}", new { activity = "Delivered" }))
            await ApiHarness.StatusAsync(forgery, HttpStatusCode.BadRequest);
        using (var wrongCustomer = await ApiHarness.SendAsync(owner, HttpMethod.Put, $"{Path(other)}/{id}", new { activity = "UserReportedSent" }))
            await ApiHarness.StatusAsync(wrongCustomer, HttpStatusCode.NotFound);
        using (var forbidden = await worker.GetAsync(path))
            await ApiHarness.StatusAsync(forbidden, HttpStatusCode.Forbidden);
        using (var deniedWrite = await ApiHarness.SendAsync(worker, HttpMethod.Put, $"{path}/{id}", new { activity = "UserReportedSent" }))
            await ApiHarness.StatusAsync(deniedWrite, HttpStatusCode.Forbidden);
        var history = await owner.GetFromJsonAsync<JsonElement>(path + "?limit=1");
        Assert.Equal(2, history.GetProperty("totalCount").GetInt32());
        Assert.True(history.GetProperty("hasMore").GetBoolean());
        await using var stored = database.Context(tenant);
        Assert.Equal(2, await stored.CustomerReminderAttempts.CountAsync());
        Assert.Empty(await stored.CustomerContacts.ToListAsync());
        Assert.Empty(await stored.CustomerWorkCommands.ToListAsync());
    }

    [PostgresFact]
    public async Task Contacts_sort_by_actual_time_and_follow_up_changes_keep_single_open_slot_and_atomic_history()
    {
        var (seed, customer, _) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new CustomerWorkService(db, new Clock());
        var first = await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact()));
        var contactId = first.Result.GetProperty("contactId").GetGuid();
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, Contact() with { ContactedAt = "2026-11-03T06:00:00Z", Note = "Gecikmeli kayıt" }));
        var page = await service.ReadAsync(customer, seed.UserId, limit: 1);
        Assert.Equal(contactId, Assert.Single(page.Contacts).Id); Assert.True(page.HasMore); Assert.Equal(2, page.ContactCount);
        Assert.Equal("Gecikmeli kayıt", Assert.Single((await service.ReadAsync(customer, seed.UserId, offset: 1, limit: 1)).Contacts).Note);
        var foreignCustomer = new Party(Guid.NewGuid(), seed.TenantId, "OTHER", "Diğer müşteri", true, false);
        db.Parties.Add(foreignCustomer); await db.SaveChangesAsync();
        var otherContact = (await service.PostAsync(foreignCustomer.Id, Guid.NewGuid(), seed.UserId, new(0, Contact()))).Result.GetProperty("contactId").GetGuid();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(2, FollowUp:
            new(FollowUpCommand.Plan, null, 0, "Takip", Day, FollowUpAction.Call, "Ara", ContactId: otherContact))));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(2, FollowUp:
            new(FollowUpCommand.Plan, null, 0, "Takip", Day.AddDays(-1), FollowUpAction.Call, "Ara"))));
        var plan = await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(2, FollowUp:
            new(FollowUpCommand.Plan, null, 0, "Takip", Day, FollowUpAction.Call, "Ara", ContactId: contactId)));
        var followId = plan.Result.GetProperty("followUp").GetProperty("id").GetGuid();
        await Assert.ThrowsAsync<CustomerWorkChangedException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(3, Contact(), FollowUp:
            new(FollowUpCommand.Plan, null, 0, "İkinci açık iş", Day, FollowUpAction.Call, "Ara"))));
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(3, FollowUp:
            new(FollowUpCommand.Complete, followId, 1, "İş tamam", Outcome: FollowUpOutcome.NoAnswer, CompletionNote: "Yanıt yok")));
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(4, FollowUp:
            new(FollowUpCommand.Plan, null, 0, "Yarın tekrar", Day.AddDays(1), FollowUpAction.Call, "Tekrar ara")));
        var follows = await service.FollowUpsAsync(customer, seed.UserId, limit: 1);
        Assert.Equal(2, follows.TotalCount); Assert.True(follows.HasMore); Assert.Null(Assert.Single(follows.Entries).CompletedAtUtc);
        var state = await service.ReadAsync(customer, seed.UserId); Assert.Equal(5, state.WorkVersion); Assert.Equal(2, state.ContactCount);
        var audit = await db.CustomerWorkCommands.SingleAsync(x => x.CustomerId == customer && x.WorkRevision == 4);
        Assert.NotNull(audit.PreviousFollowUpJson); Assert.Contains("Tamam", audit.RequestJson, StringComparison.OrdinalIgnoreCase);
    }

    [PostgresFact]
    public async Task Zero_debt_or_inactive_customers_cannot_get_new_promises_but_existing_promise_can_be_closed()
    {
        var (seed, customer, opening) = await Seed(); await using var db = database.Context(seed.TenantId); var service = new CustomerWorkService(db, new Clock());
        var created = await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(), Create())); var id = PromiseId(created.Result);
        await new CustomerCollectionService(db).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash), 500, PaymentMethod.Cash, Day, [new(CollectionTarget.Opening, opening, 500)]));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(1, Contact(10), new(PromiseAction.Rescheduled, id, 1, "Ertele", 200, Day.AddDays(3)))));
        var party = await db.Parties.SingleAsync(x => x.Id == customer); db.Entry(party).Property(x => x.IsActive).CurrentValue = false; await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, Contact())));
        await service.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, Promise: new(PromiseAction.Closed, id, 1, "Borç kalmadı; takipten çıkar")));
        Assert.Null((await service.ReadAsync(customer, seed.UserId)).ActivePromise);
        Assert.Equal(0, await db.PartyMovements.SumAsync(x => x.Amount)); Assert.Single(await db.CustomerCollections.ToListAsync());
    }
}
