using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Payments;
using Islek.Domain.Sales;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Parties;
using Islek.Infrastructure.Payments;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Refunds;
using Islek.Infrastructure.Returns;
using Islek.Infrastructure.Sales;
using Islek.Tests.Identity;
using Islek.Tests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace Islek.Tests.Parties;

public sealed class CustomerWorkListTests(PostgresFixture database) : IClassFixture<PostgresFixture>
{
    private static readonly DateOnly Today = new(2026, 11, 4);
    private sealed class Clock(DateTimeOffset? instant = null) : TimeProvider
    {
        public int Calls { get; private set; }
        public override DateTimeOffset GetUtcNow() { Calls++; return instant ?? new DateTimeOffset(2026, 11, 4, 12, 0, 0, TimeSpan.Zero); }
    }
    private static ContactInput Contact(int dayOffset = -3) => new($"{Today.AddDays(dayOffset):yyyy-MM-dd}T10:00:00Z", ContactChannel.Phone, ContactOutcome.Reached, "Görüşüldü");
    private static Guid Id(JsonElement result, string section) => result.GetProperty(section).GetProperty("id").GetGuid();
    private async Task<Guid> Party(IslekDbContext db, SeededTenant seed, string code, string name, decimal opening = 0)
    {
        var party = new Party(Guid.NewGuid(), seed.TenantId, code, name, true, true); db.Parties.Add(party); await db.SaveChangesAsync();
        if (opening > 0) await new PartyOpeningService(db, new Clock()).PostAsync(party.Id, Guid.NewGuid(), seed.UserId,
            new(PartyBalanceSide.Customer, opening, Today.AddDays(-20), 0, "Devir"));
        return party.Id;
    }

    [PostgresFact]
    public async Task Priority_uses_promise_and_follow_up_dates_and_amounts_before_paging()
    {
        var seed = await database.SeedTenantAsync();
        await using var db = database.Context(seed.TenantId);
        var work = new CustomerWorkService(db, new Clock());
        var product = new Product(Guid.NewGuid(), seed.TenantId, "WORK-SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var overdueDay = Today.AddDays(-1);
        var customers = new[] {
            (Code: "Z-OLDEST", Opening: 50m, Overdue: 0m, Promise: 10m, Day: overdueDay.AddDays(-1)),
            (Code: "Y-OVERDUE", Opening: 50m, Overdue: 100m, Promise: 10m, Day: overdueDay),
            (Code: "X-BALANCE", Opening: 300m, Overdue: 0m, Promise: 10m, Day: overdueDay),
            (Code: "W-PROMISE", Opening: 200m, Overdue: 0m, Promise: 90m, Day: overdueDay),
            (Code: "A-PROMISE", Opening: 200m, Overdue: 0m, Promise: 10m, Day: overdueDay),
            (Code: "B-TODAY", Opening: 100m, Overdue: 0m, Promise: 20m, Day: Today),
            (Code: "C-FUTURE", Opening: 100m, Overdue: 0m, Promise: 20m, Day: Today.AddDays(1))
        };
        foreach (var row in customers)
        {
            var customer = await Party(db, seed, row.Code, row.Code, row.Opening);
            if (row.Overdue > 0)
                await new SaleService(db).PostAsync(Guid.NewGuid(), seed.UserId,
                    new(customer, Today.AddDays(-10), null, [new(product.Id, 1, row.Overdue, 0, PriceMode.TaxInclusive)], Today.AddDays(-8)));
            var follow = row.Code switch {
                "B-TODAY" => new FollowUpInput(FollowUpCommand.Plan, null, 0, "Plan", Today, FollowUpAction.Call, "Ara"),
                "C-FUTURE" => new FollowUpInput(FollowUpCommand.Plan, null, 0, "Plan", Today.AddDays(-3), FollowUpAction.Call, "Ara"),
                _ => null
            };
            await work.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(),
                new(PromiseAction.Created, null, 0, "Söz", row.Promise, row.Day), follow));
        }

        var query = new CustomerWorkListQuery(db, new Clock());
        var first = await query.ReadAsync(seed.UserId, limit: 3);
        var rest = await query.ReadAsync(seed.UserId, offset: 3, limit: 10);
        Assert.Equal(first.Counts, rest.Counts);
        Assert.Equal(9, first.TotalCount);
        var entries = first.Entries.Concat(rest.Entries).ToArray();
        Assert.Equal(new[] { "Z-OLDEST", "Y-OVERDUE", "X-BALANCE", "W-PROMISE", "A-PROMISE", "C-FUTURE", "B-TODAY", "B-TODAY", "C-FUTURE" },
            entries.Select(x => x.CustomerCode));
        Assert.All(entries.Take(5), x => Assert.Equal(CustomerWorkPriority.OverduePromise, x.PriorityReason));
        Assert.Equal(new CustomerWorkPriority?[] { CustomerWorkPriority.OverdueFollowUp, CustomerWorkPriority.PromiseDueToday,
            CustomerWorkPriority.FollowUpDueToday, CustomerWorkPriority.Upcoming }, entries.Skip(5).Select(x => x.PriorityReason));
        Assert.Equal(100m, entries[1].OverdueReceivable);
        Assert.Equal(150m, entries[1].Receivable);
        Assert.Equal(0m, entries[2].OverdueReceivable);
        Assert.Equal(300m, entries[2].Receivable);
        Assert.Equal(90m, entries[3].PromiseAmount);
        Assert.Equal("NetDebtCollectionsSinceFirstContact", first.PromisePaymentEvaluation);
    }

    [PostgresFact]
    public async Task Promise_tracks_net_collections_once_and_keeps_manual_completion_separate()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true);
        await using var db = database.Context(seed.TenantId);
        var customer = await Party(db, seed, "PROGRESS", "Söz müşterisi", 500);
        var bank = TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Bank);
        var product = new Product(Guid.NewGuid(), seed.TenantId, "PROMISE-SERVICE", "Hizmet", kind: ProductKind.Service);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var sales = new SaleService(db);
        var sale = (await sales.PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today.AddDays(-10), null, [new(product.Id, 2, 100, 0, PriceMode.TaxInclusive)]))).Sale;
        var secondSale = (await sales.PostAsync(Guid.NewGuid(), seed.UserId,
            new(customer, Today.AddDays(-10), null, [new(product.Id, 1, 100, 0, PriceMode.TaxInclusive)]))).Sale;
        var payments = new SalePaymentService(db);
        // The first contact was already on Today in Turkey, although it was yesterday in UTC.
        var work = new CustomerWorkService(db, new Clock());
        var created = await work.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0,
            Contact() with { ContactedAt = $"{Today.AddDays(-1):yyyy-MM-dd}T21:30:00Z" },
            new(PromiseAction.Created, null, 0, "Söz", 150, Today),
            new(FollowUpCommand.Plan, null, 0, "Plan", Today, FollowUpAction.Call, "Ara")));
        var promise = Id(created.Result, "promise");
        var follow = Id(created.Result, "followUp");
        await payments.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(10, PaymentMethod.Bank, Today.AddDays(-1), AccountId: bank));
        await payments.PostAsync(secondSale.Id, Guid.NewGuid(), seed.UserId, new(10, PaymentMethod.Bank, Today.AddDays(1), AccountId: bank));
        await sales.PostAsync(Guid.NewGuid(), seed.UserId, new(customer, Today, null,
            [new(product.Id, 1, 200, 0, PriceMode.TaxInclusive)], ImmediatePayment: new(bank, PaymentMethod.Bank)));
        await work.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, FollowUp:
            new(FollowUpCommand.Complete, follow, 1, " tamamlandı ", Outcome: FollowUpOutcome.Contacted, CompletionNote: "Müşteri arandı.")));
        var detail = await work.ReadAsync(customer, seed.UserId);
        Assert.Equal(new PromisePaymentProgress(0, 0, 150, PromisePaymentStatus.Unpaid, false), detail.PaymentProgress);
        Assert.Equal("Müşteri arandı.", detail.LastCompletedFollowUp?.CompletionNote);

        await payments.PostAsync(sale.Id, Guid.NewGuid(), seed.UserId, new(80, PaymentMethod.Bank, Today, AccountId: bank));
        Assert.Equal(new PromisePaymentProgress(80, 80, 70, PromisePaymentStatus.PartiallyPaid, false),
            (await work.ReadAsync(customer, seed.UserId)).PaymentProgress);
        var opening = await db.PartyOpeningBalances.SingleAsync(x => x.PartyId == customer && x.Side == PartyBalanceSide.Customer);
        await new CustomerCollectionService(db).PostAsync(customer, Guid.NewGuid(), seed.UserId,
            new(bank, 90, PaymentMethod.Bank, Today, [new(CollectionTarget.Sale, sale.Id, 50), new(CollectionTarget.Opening, opening.Id, 40)]));
        Assert.Equal(new PromisePaymentProgress(170, 150, 0, PromisePaymentStatus.Fulfilled, false),
            (await work.ReadAsync(customer, seed.UserId)).PaymentProgress);

        await new SaleReturnService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(Today, "İade", [new(sale.Lines[0].Id, 2)]));
        Assert.Equal(170, (await work.ReadAsync(customer, seed.UserId)).PaymentProgress?.NetCollectedAmount);
        await new SaleRefundService(db).PostAsync(sale.Id, Guid.NewGuid(), seed.UserId,
            new(35, PaymentMethod.Bank, Today, AccountId: bank));
        var restored = new PromisePaymentProgress(135, 135, 15, PromisePaymentStatus.PartiallyPaid, false);
        Assert.Equal(restored, (await work.ReadAsync(customer, seed.UserId)).PaymentProgress);
        var list = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId);
        Assert.Equal(restored, Assert.Single(list.Entries).PaymentProgress);

        var tomorrow = new Clock(new DateTimeOffset(2026, 11, 5, 12, 0, 0, TimeSpan.Zero));
        var tomorrowWork = new CustomerWorkService(db, tomorrow);
        var overdue = await new CustomerWorkListQuery(db, tomorrow).ReadAsync(seed.UserId, CustomerWorkFilter.OverduePromises);
        Assert.Equal(new PromisePaymentProgress(145, 145, 5, PromisePaymentStatus.PartiallyPaid, true),
            Assert.Single(overdue.Entries).PaymentProgress);
        await tomorrowWork.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(2, Contact(1),
            new(PromiseAction.Rescheduled, promise, 1, "Yeni gün", 150, Today.AddDays(3))));
        Assert.Equal(new PromisePaymentProgress(145, 145, 5, PromisePaymentStatus.PartiallyPaid, false),
            (await tomorrowWork.ReadAsync(customer, seed.UserId)).PaymentProgress);
        await tomorrowWork.PostAsync(customer, Guid.NewGuid(), seed.UserId, new(3, Contact(1),
            new(PromiseAction.Superseded, promise, 2, "Yeni söz", 100, Today.AddDays(4))));
        detail = await tomorrowWork.ReadAsync(customer, seed.UserId);
        Assert.Equal(10, detail.PaymentProgress?.CoveredAmount); // Only the new contact day's payment qualifies.
        Assert.NotEqual(promise, detail.ActivePromise?.Id);
        Assert.Equal(follow, detail.LastCompletedFollowUp?.Id);
    }

    [PostgresFact]
    public async Task Filters_use_actual_open_tasks_latest_active_promises_and_all_completed_history_with_independent_counts()
    {
        var seed = await database.SeedTenantAsync(withFinancialAccounts: true); await using var db = database.Context(seed.TenantId);
        var a = await Party(db, seed, "A", "İstanbul %_ IĞDIR", 500); var b = await Party(db, seed, "B", "Gelecek", 100);
        var c = await Party(db, seed, "C", "Pasif ödenmiş müşteri", 100); var d = await Party(db, seed, "D", "WhatsApp takibi");
        var work = new CustomerWorkService(db, new Clock());
        var initial = await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(0, Contact(),
            new(PromiseAction.Created, null, 0, "Söz", 200, Today.AddDays(-1)),
            new(FollowUpCommand.Plan, null, 0, "Plan", Today.AddDays(1), FollowUpAction.Call, "Ara")));
        var firstFollow = Id(initial.Result, "followUp"); var contact = initial.Result.GetProperty("contactId").GetGuid();
        await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(1, FollowUp: new(FollowUpCommand.Complete, firstFollow, 1,
            "Erken tamamlandı", Outcome: FollowUpOutcome.Contacted, CompletionNote: "Erken görüşüldü")));
        var second = await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(2, FollowUp:
            new(FollowUpCommand.Plan, null, 0, "Eski plan", Today.AddDays(-1), FollowUpAction.Call, "Ara", ContactId: contact)));
        await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(3, FollowUp: new(FollowUpCommand.Complete, Id(second.Result, "followUp"), 1,
            "Tamamlandı", Outcome: FollowUpOutcome.NoAnswer, CompletionNote: "Yanıt yok")));
        await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(4, FollowUp:
            new(FollowUpCommand.Plan, null, 0, "Bugün ara", Today, FollowUpAction.Call, "Yeni arama", ContactId: contact)));
        await work.PostAsync(b, Guid.NewGuid(), seed.UserId, new(0, Contact(),
            new(PromiseAction.Created, null, 0, "Gelecek söz", 50, Today.AddDays(1)),
            new(FollowUpCommand.Plan, null, 0, "Gelecek takip", Today.AddDays(1), FollowUpAction.Call, "Ara")));
        var paid = await work.PostAsync(c, Guid.NewGuid(), seed.UserId, new(0, Contact(),
            new(PromiseAction.Created, null, 0, "Eski söz", 50, Today.AddDays(-1)),
            new(FollowUpCommand.Plan, null, 0, "Gecikmiş takip", Today.AddDays(-1), FollowUpAction.WhatsApp, "Mesaj hazırla")));
        var opening = await db.PartyOpeningBalances.SingleAsync(x => x.PartyId == c && x.Side == PartyBalanceSide.Customer);
        await new CustomerCollectionService(db).PostAsync(c, Guid.NewGuid(), seed.UserId,
            new(TestFinancialAccounts.Id(seed.TenantId, PaymentMethod.Cash), 100, PaymentMethod.Cash, Today, [new(CollectionTarget.Opening, opening.Id, 100)]));
        var passive = await db.Parties.SingleAsync(x => x.Id == c); db.Entry(passive).Property(x => x.IsActive).CurrentValue = false; await db.SaveChangesAsync();
        await work.PostAsync(d, Guid.NewGuid(), seed.UserId, new(0, FollowUp:
            new(FollowUpCommand.Plan, null, 0, "Bugün WhatsApp", Today, FollowUpAction.WhatsApp, "Mesaj hazırla")));
        var clock = new Clock(); var query = new CustomerWorkListQuery(db, clock);
        var all = await query.ReadAsync(seed.UserId, limit: 1);
        Assert.Equal(1, clock.Calls); Assert.Equal(Today, all.Today); Assert.Equal("Europe/Istanbul", all.TimeZone);
        Assert.Equal(7, all.TotalCount); Assert.Equal(4, all.CustomerCount); Assert.True(all.HasMore);
        Assert.Equal(new WorkListCounts(7, 1, 1, 1, 2), all.Counts);
        var today = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.TodayCalls);
        var todayRow = Assert.Single(today.Entries); Assert.Equal(a, todayRow.CustomerId); Assert.Equal(FollowUpAction.Call, todayRow.Action);
        Assert.Equal(500, todayRow.Receivable); Assert.Equal(5, todayRow.WorkVersion);
        var overdue = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.OverduePromises);
        Assert.Equal(a, Assert.Single(overdue.Entries).CustomerId);
        var fullList = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId);
        var paidRow = Assert.Single(fullList.Entries, x => x.CustomerId == c && x.Kind == "Promise");
        Assert.Equal(0, paidRow.Receivable); Assert.Equal(50, paidRow.PromiseAmount); Assert.False(paidRow.IsActive);
        Assert.Equal(PromisePaymentStatus.Fulfilled, paidRow.PaymentProgress?.Status);
        Assert.Equal(CustomerWorkPriority.PromiseFulfilled, fullList.Entries[^1].PriorityReason);
        var completed = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.CompletedFollowUps, limit: 1);
        Assert.Equal(2, completed.TotalCount); Assert.Equal(1, completed.CustomerCount); Assert.Equal(all.Counts, completed.Counts);
        Assert.NotNull(Assert.Single(completed.Entries).CompletedAtUtc); Assert.NotNull(completed.Entries[0].CompletionNote);
        var completedAll = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.CompletedFollowUps);
        Assert.All(completedAll.Entries, x => Assert.Null(x.PriorityReason));
        Assert.Contains(completedAll.Entries, x => x.DueOn > Today); // Completion, not scheduled day, controls membership.
        var oldFollow = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.OverdueFollowUps);
        Assert.Equal(c, Assert.Single(oldFollow.Entries).CustomerId); Assert.Equal(FollowUpAction.WhatsApp, oldFollow.Entries[0].Action);
        var searched = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, search: "istanbul %_");
        Assert.Equal(2, searched.TotalCount); Assert.Equal(1, searched.CustomerCount); Assert.Equal(2, searched.Counts.CompletedFollowUps);
        Assert.All((await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, search: "ığdır")).Entries, x => Assert.Equal(a, x.CustomerId));
        var empty = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, search: "no such customer");
        Assert.Equal(new WorkListCounts(0, 0, 0, 0, 0), empty.Counts); Assert.Empty(empty.Entries);
        // Only the current revision matters; a date-only reschedule does not update the open call's due day.
        await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(5, Contact(0),
            new(PromiseAction.Rescheduled, Id(initial.Result, "promise"), 1, "Yeni gün", 200, Today.AddDays(2))));
        var changed = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.OverduePromises);
        Assert.Empty(changed.Entries);
        await work.PostAsync(c, Guid.NewGuid(), seed.UserId, new(1, Promise:
            new(PromiseAction.Cancelled, Id(paid.Result, "promise"), 1, "İptal")));
        Assert.Empty((await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.OverduePromises)).Entries);
        var replacement = await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(6, Contact(0),
            new(PromiseAction.Superseded, Id(initial.Result, "promise"), 2, "Yeni taahhüt", 100, Today.AddDays(1))));
        var replacementId = Id(replacement.Result, "promise");
        var active = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId);
        Assert.Equal(2, active.Entries.Count(x => x.Kind == "Promise"));
        Assert.DoesNotContain(active.Entries, x => x.Kind == "Promise" && x.Id == Id(initial.Result, "promise"));
        Assert.Contains(active.Entries, x => x.Kind == "Promise" && x.Id == replacementId);
        await work.PostAsync(a, Guid.NewGuid(), seed.UserId, new(7, Promise: new(PromiseAction.Closed, replacementId, 1, "Takipten çıkar")));
        var afterClose = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId);
        Assert.Equal(b, Assert.Single(afterClose.Entries, x => x.Kind == "Promise").CustomerId);
    }

    [PostgresFact]
    public async Task Istanbul_midnight_changes_today_calls_and_past_promise_filter_using_one_clock_read()
    {
        var seed = await database.SeedTenantAsync(); await using var db = database.Context(seed.TenantId);
        var customer = await Party(db, seed, "MIDNIGHT", "Gece yarısı", 100);
        await new CustomerWorkService(db, new Clock()).PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, Contact(),
            new(PromiseAction.Created, null, 0, "Söz", 20, Today.AddDays(-1)),
            new(FollowUpCommand.Plan, null, 0, "Ara", Today, FollowUpAction.Call, "Ara")));
        foreach (var (instant, expectedToday, calls, overdue) in new[] {
            (new DateTimeOffset(2026, 11, 3, 20, 59, 59, TimeSpan.Zero), Today.AddDays(-1), 0, 0),
            (new DateTimeOffset(2026, 11, 3, 21, 0, 0, TimeSpan.Zero), Today, 1, 1) })
        {
            var clock = new Clock(instant); var page = await new CustomerWorkListQuery(db, clock).ReadAsync(seed.UserId);
            Assert.Equal(1, clock.Calls); Assert.Equal(expectedToday, page.Today); Assert.Equal(instant, page.RequestedAtUtc);
            Assert.Equal(calls, page.Counts.TodayCalls); Assert.Equal(overdue, page.Counts.OverduePromises);
        }
    }

    [PostgresFact]
    public async Task More_than_100_items_keep_stable_pages_counts_and_snapshot_when_task_is_completed_between_reads()
    {
        var seed = await database.SeedTenantAsync(); Guid customer;
        await using (var db = database.Context(seed.TenantId))
        {
            customer = await Party(db, seed, "P-000", "İlk müşteri");
            for (var i = 0; i < 101; i++)
            {
                var partyId = i == 0 ? customer : await Party(db, seed, $"P-{i:D3}", "Müşteri");
                await new CustomerWorkService(db, new Clock()).PostAsync(partyId, Guid.NewGuid(), seed.UserId, new(0, FollowUp:
                    new(FollowUpCommand.Plan, null, 0, "Plan", Today, FollowUpAction.Call, "Ara")));
            }
            var query = new CustomerWorkListQuery(db, new Clock());
            var first = await query.ReadAsync(seed.UserId, CustomerWorkFilter.TodayCalls, limit: 100);
            var last = await query.ReadAsync(seed.UserId, CustomerWorkFilter.TodayCalls, offset: 100, limit: 100);
            Assert.Equal(101, first.TotalCount); Assert.Equal(101, first.CustomerCount); Assert.Equal(first.Counts, last.Counts);
            Assert.Equal(100, first.Entries.Count); Assert.Single(last.Entries); Assert.False(last.HasMore);
            Assert.Equal(101, first.Entries.Concat(last.Entries).Select(x => (x.Kind, x.Id)).Distinct().Count());
            var beyond = await query.ReadAsync(seed.UserId, offset: int.MaxValue);
            Assert.Empty(beyond.Entries); Assert.Equal(first.Counts, beyond.Counts);
        }
        var interceptor = new BeforePage(async () => {
            await using var writer = database.Context(seed.TenantId, admin: true);
            var follow = await writer.CustomerFollowUps.SingleAsync(x => x.CustomerId == customer);
            await new CustomerWorkService(writer, new Clock()).PostAsync(customer, Guid.NewGuid(), seed.UserId, new(1, FollowUp:
                new(FollowUpCommand.Complete, follow.Id, 1, "Tamamla", Outcome: FollowUpOutcome.Contacted, CompletionNote: "Görüşüldü")));
        });
        await using var reader = new IslekDbContext(new DbContextOptionsBuilder<IslekDbContext>().UseNpgsql(database.AppConnectionString)
            .AddInterceptors(interceptor).Options, new TestTenantContext(seed.TenantId));
        var snapshot = await new CustomerWorkListQuery(reader, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.TodayCalls);
        Assert.True(interceptor.Called); Assert.Equal(101, snapshot.TotalCount); Assert.Equal(101, snapshot.Counts.TodayCalls);
        var old = Assert.Single(snapshot.Entries, x => x.CustomerId == customer); Assert.Null(old.CompletedAtUtc); Assert.Equal(1, old.WorkVersion);
        var fresh = await new CustomerWorkListQuery(reader, new Clock()).ReadAsync(seed.UserId, CustomerWorkFilter.TodayCalls);
        Assert.Equal(100, fresh.TotalCount); Assert.Equal(1, fresh.Counts.CompletedFollowUps); Assert.DoesNotContain(fresh.Entries, x => x.CustomerId == customer);
    }
    private sealed class BeforePage(Func<Task> write) : DbCommandInterceptor
    {
        public bool Called { get; private set; }
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (!Called && command.CommandText.Contains("OFFSET", StringComparison.Ordinal)) { Called = true; await write(); }
            return result;
        }
    }

    [PostgresFact]
    public async Task API_validates_filters_and_paging_with_current_owner_tenant_and_cache_protection()
    {
        using var app = new ApiHarness(database); using var owner = app.Client(); using var worker = app.Client(); using var anonymous = app.Client();
        var actor = await ApiHarness.RegisterAsync(owner); var employee = await ApiHarness.RegisterAsync(worker);
        var tenant = await ApiHarness.CreateTenantAsync(owner); var membership = await ApiHarness.AddEmployeeAsync(owner, tenant, employee);
        var path = $"/api/v1/tenants/{tenant}/collection-work";
        foreach (var filter in Enum.GetNames<CustomerWorkFilter>())
        {
            using var response = await owner.GetAsync(path + "?filter=" + filter); await ApiHarness.StatusAsync(response, HttpStatusCode.OK);
            Assert.True(response.Headers.CacheControl!.NoStore); Assert.True(response.Headers.CacheControl.NoCache);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(); Assert.Equal(0, body.GetProperty("totalCount").GetInt32());
            Assert.Equal(filter, body.GetProperty("filter").GetString());
        }
        foreach (var query in new[] { "filter=unknown", "filter=999", "limit=0", "limit=101", "offset=-1", "filter=AllOpen&filter=TodayCalls", "search=" + new string('x', 201) })
        { using var bad = await owner.GetAsync(path + "?" + query); await ApiHarness.StatusAsync(bad, HttpStatusCode.BadRequest); Assert.True(bad.Headers.CacheControl!.NoStore); }
        foreach (var (client, status) in new[] { (worker, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        { using var denied = await client.GetAsync(path); await ApiHarness.StatusAsync(denied, status); Assert.True(denied.Headers.CacheControl!.NoStore); }
        await using (var db = database.Context(tenant))
        { var member = await db.Memberships.SingleAsync(x => x.Id == membership); member.ConfigureSalesAccess(MembershipRole.Cashier, true, true, true, true, true, 100); await db.SaveChangesAsync(); }
        using (var cashier = await worker.GetAsync(path)) await ApiHarness.StatusAsync(cashier, HttpStatusCode.Forbidden);
        var other = await ApiHarness.CreateTenantAsync(worker);
        using (var foreign = await owner.GetAsync($"/api/v1/tenants/{other}/collection-work")) await ApiHarness.StatusAsync(foreign, HttpStatusCode.Forbidden);
        await using (var db = database.Context(tenant, admin: true))
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE islek.memberships SET role = 'Employee' WHERE tenant_id = {tenant} AND user_id = {actor}");
        using var revoked = await owner.GetAsync(path); await ApiHarness.StatusAsync(revoked, HttpStatusCode.Forbidden);
    }

    [PostgresFact]
    public async Task Nonempty_work_lists_and_search_counts_follow_tenant_on_reused_connections()
    {
        var first = await database.SeedTenantAsync(); var second = await database.SeedTenantAsync();
        foreach (var seed in new[] { first, second })
        {
            await using var db = database.Context(seed.TenantId);
            var customer = await Party(db, seed, seed == first ? "FIRST" : "SECOND", "İşletmeye özel müşteri");
            await new CustomerWorkService(db, new Clock()).PostAsync(customer, Guid.NewGuid(), seed.UserId, new(0, FollowUp:
                new(FollowUpCommand.Plan, null, 0, "Plan", Today, FollowUpAction.Call, "Ara")));
        }
        foreach (var seed in new[] { first, second, first })
        {
            await using var db = database.Context(seed.TenantId);
            var page = await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId);
            Assert.Equal(seed == first ? "FIRST" : "SECOND", Assert.Single(page.Entries).CustomerCode);
            Assert.Equal(1, page.Counts.TodayCalls); Assert.Equal(1, page.CustomerCount);
            Assert.Empty((await new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed.UserId, search: seed == first ? "SECOND" : "FIRST")).Entries);
            await Assert.ThrowsAsync<Islek.Infrastructure.Sales.SaleAccessDeniedException>(() =>
                new CustomerWorkListQuery(db, new Clock()).ReadAsync(seed == first ? second.UserId : first.UserId));
        }
        await using var unresolved = database.Context(null);
        await Assert.ThrowsAsync<Islek.Infrastructure.Sales.SaleAccessDeniedException>(() =>
            new CustomerWorkListQuery(unresolved, new Clock()).ReadAsync(first.UserId));
    }
}
