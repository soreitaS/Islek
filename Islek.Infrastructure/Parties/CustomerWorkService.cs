using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Reports;
using Islek.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Parties;

public sealed record ContactInput(string ContactedAt, ContactChannel Channel, ContactOutcome Outcome, string Note);
public sealed record PromiseInput(PromiseAction Action, Guid? Id, int ExpectedRevision, string Reason,
    decimal? Amount = null, DateOnly? PromisedFor = null);
public enum FollowUpCommand { Plan, Change, Complete }
public sealed record FollowUpInput(FollowUpCommand Command, Guid? Id, int ExpectedRevision, string Reason,
    DateOnly? FollowUpOn = null, FollowUpAction? Action = null, string? Instruction = null,
    Guid? ContactId = null, Guid? PromiseId = null, FollowUpOutcome? Outcome = null, string? CompletionNote = null);
public sealed record CustomerWorkInput(int? ExpectedVersion, ContactInput? Contact = null, PromiseInput? Promise = null, FollowUpInput? FollowUp = null);
public sealed record PromiseView(Guid Id, Guid CustomerId, Guid InitialContactId, decimal CustomerReceivableAtRecord,
    Guid? ReplacesPromiseId, CustomerPromiseRevision Current);
public sealed record WorkCommandResult(int WorkVersion, Guid? ContactId, PromiseView? Promise, CustomerFollowUp? FollowUp);
public sealed record CustomerWorkView(Guid CustomerId, int WorkVersion, PromiseView? ActivePromise, CustomerFollowUp? OpenFollowUp,
    int ContactCount, int Offset, int Limit, bool HasMore, List<CustomerContact> Contacts)
{
    public DateOnly Today { get; init; }
    public CustomerAgingEntry Balance { get; init; } = new();
    public PromisePaymentProgress? PaymentProgress { get; init; }
    public CustomerFollowUp? LastCompletedFollowUp { get; init; }
}
public sealed record PromiseHistory(Guid PromiseId, int TotalCount, int Offset, int Limit, bool HasMore, List<CustomerPromiseRevision> Entries);
public sealed record FollowUpHistory(int TotalCount, int Offset, int Limit, bool HasMore, List<CustomerFollowUp> Entries);
public sealed record PromisePage(int TotalCount, int Offset, int Limit, bool HasMore, List<PromiseView> Entries);
public sealed record CustomerDebtReminder(Guid CustomerId, string CustomerName, string? Phone, decimal Receivable,
    decimal OverdueReceivable, DateTimeOffset PreparedAtUtc, string? Message);
public enum ReminderActivity { WhatsAppOpenRequested, UserReportedSent }
public sealed record ReminderAttemptView(Guid Id, string ActorName, DateTimeOffset? OpenRequestedAtUtc,
    DateTimeOffset? UserReportedSentAtUtc, bool CanReportSent)
{
    public string ProviderDeliveryStatus => "Unavailable";
}
public sealed record ReminderAttemptPage(int TotalCount, int Offset, int Limit, bool HasMore, List<ReminderAttemptView> Entries);
public sealed class CustomerWorkChangedException : Exception;
public sealed class CustomerWorkKeyConflictException : Exception;

public sealed class CustomerWorkService(IslekDbContext db, TimeProvider clock)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static DateOnly LocalDay(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Zone).DateTime);
    private static string Text(string? value, int max)
    { value = value?.Trim(); return string.IsNullOrEmpty(value) || value.Length > max ? throw new ArgumentException($"1–{max} karakterlik metin girin.") : value; }
    private static void Date(DateOnly? day) { if (day is null || day < new DateOnly(2000, 1, 1) || day > new DateOnly(2100, 12, 31)) throw new ArgumentException("2000–2100 aralığında bir gün girin."); }
    private async Task Owner(Guid actor, CancellationToken ct)
    {
        if (db.CurrentTenantId is null || !await db.Memberships.AnyAsync(x => x.UserId == actor && x.IsActive && x.Role == MembershipRole.Owner, ct))
            throw new SaleAccessDeniedException();
    }
    private async Task<Party> Customer(Guid id, CancellationToken ct) => await db.Parties.AsNoTracking()
        .SingleOrDefaultAsync(x => x.Id == id && x.IsCustomer && !x.IsGeneralCustomer, ct) ?? throw new KeyNotFoundException();
    private static PromiseView View(CustomerPaymentPromise head, CustomerPromiseRevision revision) =>
        new(head.Id, head.CustomerId, head.ContactId, head.CustomerReceivableAtRecord, head.ReplacesPromiseId, revision);

    public async Task<CustomerDebtReminder> PrepareReminderAsync(Guid customer, Guid actor, CancellationToken ct = default)
    {
        var preparedAt = clock.GetUtcNow();
        var today = LocalDay(preparedAt);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await Owner(actor, ct);
        var party = await Customer(customer, ct);
        if (!party.IsActive)
            throw new ArgumentException("Hatırlatma hazırlamak için aktif bir müşteri seçin.");

        var balance = await new CustomerReceivablesQuery(db, clock).CustomerRows(today)
            .SingleOrDefaultAsync(x => x.CustomerId == customer, ct);
        var receivable = balance?.Receivable ?? 0;
        var overdue = balance is null ? 0
            : balance.Overdue1To30 + balance.Overdue31To60 + balance.Overdue61To90 + balance.OverdueOver90;
        string? message = null;
        if (receivable > 0)
        {
            var business = await db.Tenants.Where(x => x.Id == party.TenantId).Select(x => x.Name).SingleAsync(ct);
            var culture = CultureInfo.GetCultureInfo("tr-TR");
            var overdueLine = overdue > 0 ? $"\nVadesi geçmiş tutar: {overdue.ToString("N2", culture)} TL." : "";
            message = $"Merhaba {party.Name},\n{business} kayıtlarında {today.ToString("dd.MM.yyyy", culture)} itibarıyla açık borcunuz {receivable.ToString("N2", culture)} TL.{overdueLine}\nÖdeme yaptıysanız bizimle iletişime geçebilirsiniz. Teşekkür ederiz.";
        }
        await tx.CommitAsync(ct);
        return new(customer, party.Name, party.Phone, receivable, overdue, preparedAt, message);
    }

    public async Task<ReminderAttemptPage> ReadReminderAttemptsAsync(Guid customer, Guid actor, int offset, int limit, CancellationToken ct)
    {
        Page(offset, limit);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await Owner(actor, ct);
        await Customer(customer, ct);
        var query = db.CustomerReminderAttempts.AsNoTracking().Where(x => x.CustomerId == customer);
        var count = await query.CountAsync(ct);
        var entries = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit)
            .Select(x => new ReminderAttemptView(x.Id, x.CreatedByName, x.OpenRequestedAtUtc, x.UserReportedSentAtUtc,
                x.CreatedByUserId == actor && x.UserReportedSentAtUtc == null)).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(count, offset, limit, (long)offset + entries.Count < count, entries);
    }

    public async Task<ReminderAttemptView> RecordReminderActivityAsync(Guid customer, Guid actor, Guid attemptId,
        ReminderActivity activity, CancellationToken ct)
    {
        if (attemptId == Guid.Empty || !Enum.IsDefined(activity))
            throw new ArgumentException("Hatırlatma işlemi geçersiz.");
        var tenant = db.CurrentTenantId ?? throw new SaleAccessDeniedException();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await InventoryPostingLock.AcquireAsync(db, tenant, ct);
        await Owner(actor, ct);
        var party = await Customer(customer, ct);
        var attempt = await db.CustomerReminderAttempts.SingleOrDefaultAsync(x => x.Id == attemptId, ct);
        var now = clock.GetUtcNow();
        if (attempt is not null)
        {
            if (attempt.CustomerId != customer || attempt.CreatedByUserId != actor)
                throw new KeyNotFoundException();
            if (activity == ReminderActivity.UserReportedSent)
                attempt.ReportSent(now);
            else if (attempt.OpenRequestedAtUtc is null)
                throw new CustomerWorkChangedException();
        }
        else
        {
            if (!party.IsActive) throw new ArgumentException("Aktif müşteri seçin.");
            var name = await db.Users.Where(x => x.Id == actor).Select(x => x.DisplayName).SingleAsync(ct);
            attempt = new(tenant, customer, attemptId, actor, name, now, activity == ReminderActivity.WhatsAppOpenRequested);
            db.CustomerReminderAttempts.Add(attempt);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(attempt.Id, attempt.CreatedByName, attempt.OpenRequestedAtUtc, attempt.UserReportedSentAtUtc,
            attempt.UserReportedSentAtUtc is null);
    }

    public async Task<CustomerWorkView> ReadAsync(Guid customer, Guid actor, int offset = 0, int limit = 25, CancellationToken ct = default)
    {
        Page(offset, limit);
        var today = LocalDay(clock.GetUtcNow());
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await Owner(actor, ct);
        var party = await Customer(customer, ct);
        var balance = await new CustomerReceivablesQuery(db, clock).CustomerRows(today)
            .SingleOrDefaultAsync(x => x.CustomerId == customer, ct)
            ?? new CustomerAgingEntry { CustomerId = party.Id, Code = party.Code, Name = party.Name, IsActive = party.IsActive };
        var version = await db.CustomerWorkStates.Where(x => x.CustomerId == customer).Select(x => (int?)x.Revision).SingleOrDefaultAsync(ct) ?? 0;
        var active = await db.CustomerPaymentPromises.AsNoTracking().SingleOrDefaultAsync(x => x.CustomerId == customer && x.CurrentStatus == PromiseStatus.Active, ct);
        var promise = active is null ? null : View(active, await db.CustomerPromiseRevisions.AsNoTracking().SingleAsync(x => x.PromiseId == active.Id && x.Revision == active.CurrentRevision, ct));
        PromisePaymentProgress? paymentProgress = null;
        if (promise is not null)
        {
            var netCollected = await new CustomerPromisePayments(db).Active(today).Where(x => x.PromiseId == promise.Id)
                .Select(x => x.NetCollected).SingleAsync(ct);
            paymentProgress = PromisePaymentProgress.Calculate(promise.Current.Amount, netCollected, promise.Current.PromisedFor, today);
        }
        var follow = await db.CustomerFollowUps.AsNoTracking().SingleOrDefaultAsync(x => x.CustomerId == customer && x.CompletedAtUtc == null, ct);
        var lastCompleted = await db.CustomerFollowUps.AsNoTracking().Where(x => x.CustomerId == customer && x.CompletedAtUtc != null)
            .OrderByDescending(x => x.CompletedAtUtc).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);
        var contacts = db.CustomerContacts.AsNoTracking().Where(x => x.CustomerId == customer);
        var count = await contacts.CountAsync(ct);
        var rows = await contacts.OrderByDescending(x => x.ContactedAtUtc).ThenByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(customer, version, promise, follow, count, offset, limit, (long)offset + rows.Count < count, rows)
        {
            Today = today,
            Balance = balance,
            PaymentProgress = paymentProgress,
            LastCompletedFollowUp = lastCompleted
        };
    }
    public async Task<PromiseHistory> HistoryAsync(Guid customer, Guid promise, Guid actor, int offset = 0, int limit = 25, CancellationToken ct = default)
    {
        Page(offset, limit); await Owner(actor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (!await db.CustomerPaymentPromises.AnyAsync(x => x.Id == promise && x.CustomerId == customer, ct)) throw new KeyNotFoundException();
        var query = db.CustomerPromiseRevisions.AsNoTracking().Where(x => x.PromiseId == promise && x.CustomerId == customer);
        var count = await query.CountAsync(ct); var rows = await query.OrderByDescending(x => x.Revision).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct); return new(promise, count, offset, limit, (long)offset + rows.Count < count, rows);
    }
    public async Task<FollowUpHistory> FollowUpsAsync(Guid customer, Guid actor, int offset = 0, int limit = 25, CancellationToken ct = default)
    {
        Page(offset, limit); await Owner(actor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct); await Customer(customer, ct);
        var query = db.CustomerFollowUps.AsNoTracking().Where(x => x.CustomerId == customer);
        var count = await query.CountAsync(ct); var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id).Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct); return new(count, offset, limit, (long)offset + rows.Count < count, rows);
    }
    public async Task<PromisePage> PromisesAsync(Guid customer, Guid actor, int offset = 0, int limit = 25, CancellationToken ct = default)
    {
        Page(offset, limit); await Owner(actor, ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct); await Customer(customer, ct);
        var heads = db.CustomerPaymentPromises.AsNoTracking().Where(x => x.CustomerId == customer);
        var count = await heads.CountAsync(ct);
        var query = from h in heads join r in db.CustomerPromiseRevisions.AsNoTracking()
            on new { Id = h.Id, Revision = h.CurrentRevision } equals new { Id = r.PromiseId, r.Revision }
            orderby h.CreatedAtUtc descending, h.Id
            select new PromiseView(h.Id, h.CustomerId, h.ContactId, h.CustomerReceivableAtRecord, h.ReplacesPromiseId, r);
        var rows = await query.Skip(offset).Take(limit).ToListAsync(ct);
        await tx.CommitAsync(ct); return new(count, offset, limit, (long)offset + rows.Count < count, rows);
    }
    private static void Page(int offset, int limit) { if (offset < 0 || limit is < 1 or > 100) throw new ArgumentException("Sayfalama geçersiz."); }

    public async Task<(JsonElement Result, bool Replayed)> PostAsync(Guid customer, Guid key, Guid actor, CustomerWorkInput input, CancellationToken ct = default)
    {
        if (db.ChangeTracker.HasChanges()) throw new InvalidOperationException("Komuttan önce bekleyen veri değişikliklerini kaydedin.");
        if (key == Guid.Empty || customer == Guid.Empty || actor == Guid.Empty || input.ExpectedVersion is null or < 0 ||
            input is { Contact: null, Promise: null, FollowUp: null }) throw new ArgumentException("İşlem anahtarı, müşteri, sürüm ve en az bir işlem gereklidir.");
        input = Normalize(input);
        var request = JsonSerializer.Serialize(new { customer, actor, input }, Json);
        var hash = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request)));
        var now = clock.GetUtcNow(); var tenant = db.CurrentTenantId ?? throw new SaleAccessDeniedException();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Shared with financial posting: the receivable validation and work write cannot race a collection/return.
            await InventoryPostingLock.AcquireAsync(db, tenant, ct); await Owner(actor, ct);
            var replay = await db.CustomerWorkCommands.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key, ct);
            if (replay is not null)
            {
                if (replay.RequestHash != hash) throw new CustomerWorkKeyConflictException();
                var original = JsonSerializer.Deserialize<JsonElement>(replay.ResultJson, Json);
                await tx.CommitAsync(ct); return (original, true);
            }
            var party = await Customer(customer, ct);
            var state = await db.CustomerWorkStates.SingleOrDefaultAsync(x => x.CustomerId == customer, ct);
            if ((state?.Revision ?? 0) != input.ExpectedVersion) throw new CustomerWorkChangedException();
            if (state is null) { state = new(tenant, customer); db.CustomerWorkStates.Add(state); }
            var name = await db.Users.Where(x => x.Id == actor).Select(x => x.DisplayName).SingleAsync(ct);
            CustomerContact? contact = null;
            if (input.Contact is { } c)
            {
                if (!party.IsActive) throw new ArgumentException("Aktif müşteri seçin.");
                var instant = ParseInstant(c.ContactedAt);
                if (instant > now || LocalDay(instant) < new DateOnly(2000, 1, 1) || LocalDay(instant) > new DateOnly(2100, 12, 31))
                    throw new ArgumentException("Temas zamanı gelecekte veya 2000–2100 aralığı dışında olamaz.");
                contact = new(tenant, customer, instant, c.Channel, c.Outcome, c.Note, actor, name); db.CustomerContacts.Add(contact);
            }
            var changedPromise = input.Promise is { } p ? await Promise(p, party, contact, actor, name, now, ct) : null;
            string? beforeFollow = null; CustomerFollowUp? changedFollow = null;
            if (input.FollowUp is { } f)
            {
                if (!Enum.IsDefined(f.Command)) throw new ArgumentException("Takip işlemi geçersiz.");
                if (!party.IsActive) throw new ArgumentException("Aktif müşteri seçin.");
                if (f.Command == FollowUpCommand.Plan)
                {
                    if (f.Id.HasValue || f.ExpectedRevision != 0 || await db.CustomerFollowUps.AnyAsync(x => x.CustomerId == customer && x.CompletedAtUtc == null, ct)) throw new CustomerWorkChangedException();
                    changedFollow = new(tenant, customer, actor, name); db.CustomerFollowUps.Add(changedFollow);
                }
                else
                {
                    changedFollow = await db.CustomerFollowUps.SingleOrDefaultAsync(x => x.CustomerId == customer && x.Id == f.Id, ct) ?? throw new KeyNotFoundException();
                    if (changedFollow.Revision != f.ExpectedRevision || changedFollow.CompletedAtUtc.HasValue) throw new CustomerWorkChangedException();
                    beforeFollow = JsonSerializer.Serialize(changedFollow, Json);
                }
                if (f.Command == FollowUpCommand.Complete)
                {
                    if (f.FollowUpOn.HasValue || f.Action.HasValue || f.Instruction is not null || f.ContactId.HasValue || f.PromiseId.HasValue || f.Outcome is null)
                        throw new ArgumentException("Tamamlamada yalnız sonuç ve sonuç notu girin.");
                    changedFollow.Complete(now, actor, f.Outcome.Value, Text(f.CompletionNote, 500));
                }
                else
                {
                    if (f.Outcome.HasValue || f.CompletionNote is not null || f.Action is null || !Enum.IsDefined(f.Action.Value)) throw new ArgumentException("Takip planı geçersiz.");
                    Date(f.FollowUpOn); var instruction = Text(f.Instruction, 500);
                    var contactId = f.ContactId ?? contact?.Id;
                    var source = contactId == contact?.Id ? contact : contactId.HasValue
                        ? await db.CustomerContacts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == contactId && x.CustomerId == customer, ct) ?? throw new KeyNotFoundException() : null;
                    var promiseId = f.PromiseId ?? (input.Promise is null ? null : changedPromise?.Id);
                    if (promiseId.HasValue)
                    {
                        var linked = promiseId == changedPromise?.Id ? changedPromise : await db.CustomerPaymentPromises.AsNoTracking().SingleOrDefaultAsync(x => x.Id == promiseId && x.CustomerId == customer, ct) ?? throw new KeyNotFoundException();
                        var linkedRevision = db.CustomerPromiseRevisions.Local.FirstOrDefault(x => x.PromiseId == linked!.Id && x.Revision == linked.CurrentRevision)
                            ?? await db.CustomerPromiseRevisions.AsNoTracking().SingleAsync(x => x.PromiseId == linked!.Id && x.Revision == linked.CurrentRevision, ct);
                        if (source is not null && source.Id != linkedRevision.ContactId) throw new ArgumentException("Takip teması ve sözün etkin teması uyuşmuyor.");
                    }
                    if (f.FollowUpOn < (source is null ? LocalDay(now) : LocalDay(source.ContactedAtUtc))) throw new ArgumentException("Takip günü temas gününden veya bağımsız planda bugünden önce olamaz.");
                    if (f.Command == FollowUpCommand.Change && changedFollow.FollowUpOn == f.FollowUpOn && changedFollow.Action == f.Action &&
                        changedFollow.Instruction == instruction && changedFollow.ContactId == contactId && changedFollow.PromiseId == promiseId)
                        throw new ArgumentException("Takip planında değişiklik yok.");
                    changedFollow.Plan(f.FollowUpOn!.Value, f.Action.Value, instruction, contactId, promiseId);
                }
            }
            state.Advance(); await db.SaveChangesAsync(ct);
            var current = changedPromise is null ? null : View(changedPromise, await db.CustomerPromiseRevisions.AsNoTracking()
                .SingleAsync(x => x.PromiseId == changedPromise.Id && x.Revision == changedPromise.CurrentRevision, ct));
            var result = new WorkCommandResult(state.Revision, contact?.Id, current, changedFollow);
            db.CustomerWorkCommands.Add(new(key, tenant, customer, actor, hash, request, JsonSerializer.Serialize(result, Json), state.Revision, beforeFollow));
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return (JsonSerializer.SerializeToElement(result, Json), false);
        }
        catch { db.ChangeTracker.Clear(); throw; }
    }

    private async Task<CustomerPaymentPromise> Promise(PromiseInput input, Party party, CustomerContact? contact, Guid actor, string name, DateTimeOffset now, CancellationToken ct)
    {
        if (!Enum.IsDefined(input.Action) || input.ExpectedRevision < 0) throw new ArgumentException("Söz işlemi geçersiz.");
        CustomerPaymentPromise? head = null; CustomerPromiseRevision? previous = null;
        if (input.Action != PromiseAction.Created)
        {
            head = await db.CustomerPaymentPromises.SingleOrDefaultAsync(x => x.Id == input.Id && x.CustomerId == party.Id, ct) ?? throw new KeyNotFoundException();
            if (head.CurrentRevision != input.ExpectedRevision || head.CurrentStatus != PromiseStatus.Active) throw new CustomerWorkChangedException();
            previous = await db.CustomerPromiseRevisions.AsNoTracking().SingleAsync(x => x.PromiseId == head.Id && x.Revision == head.CurrentRevision, ct);
        }
        else if (input.Id.HasValue || input.ExpectedRevision != 0 || await db.CustomerPaymentPromises.AnyAsync(x => x.CustomerId == party.Id && x.CurrentStatus == PromiseStatus.Active, ct)) throw new CustomerWorkChangedException();
        var terminal = input.Action is PromiseAction.Cancelled or PromiseAction.Closed;
        if (terminal)
        {
            if (input.Amount.HasValue || input.PromisedFor.HasValue) throw new ArgumentException("İptal/kapatma tutarı veya söz gününü değiştiremez.");
            var closing = new CustomerPromiseRevision(head!, previous, input.Action, previous!.Amount, previous.PromisedFor,
                previous.ContactId, null, input.Reason, actor, name); head!.Apply(closing); db.CustomerPromiseRevisions.Add(closing); return head;
        }
        if (!party.IsActive) throw new ArgumentException("Aktif müşteri seçin.");
        if (input.Action is PromiseAction.Created or PromiseAction.Rescheduled or PromiseAction.Superseded && (contact is null || contact.Outcome != ContactOutcome.Reached))
            throw new ArgumentException("Yeni söz veya yeniden planlama için yeni bir görüşüldü teması gereklidir.");
        if (input.Action == PromiseAction.Corrected && contact is not null) throw new ArgumentException("Düzeltme mevcut kaynak teması korur; yeni temasla yeniden planlama kullanın.");
        var source = input.Action == PromiseAction.Corrected
            ? await db.CustomerContacts.AsNoTracking().SingleAsync(x => x.Id == previous!.ContactId && x.CustomerId == party.Id, ct) : contact!;
        if (previous is not null && input.Action is PromiseAction.Rescheduled or PromiseAction.Superseded)
        {
            var oldContact = await db.CustomerContacts.AsNoTracking().SingleAsync(x => x.Id == previous.ContactId, ct);
            if (source.ContactedAtUtc < oldContact.ContactedAtUtc) throw new ArgumentException("Yeni görüşme önceki etkin temastan önce olamaz.");
        }
        Date(input.PromisedFor);
        if (input.Amount is not { } amount || amount is <= 0 or > 1000000000 || decimal.Round(amount, 2) != amount || input.PromisedFor < LocalDay(source.ContactedAtUtc))
            throw new ArgumentException("Söz tutarı veya günü geçersiz.");
        var receivable = await new CustomerReceivablesQuery(db, clock).CustomerRows(LocalDay(now))
            .Where(x => x.CustomerId == party.Id).Select(x => (decimal?)x.Receivable).SingleOrDefaultAsync(ct) ?? 0;
        if (receivable <= 0 || ((previous is null || input.Action == PromiseAction.Superseded || amount != previous.Amount) && amount > receivable))
            throw new ArgumentException("Yeni/değişen söz tutarı güncel müşteri alacağını aşamaz; pozitif alacak gereklidir.");
        if (input.Action == PromiseAction.Corrected && amount == previous!.Amount && input.PromisedFor == previous.PromisedFor)
            throw new ArgumentException("Ödeme sözünde değişiklik yok.");
        if (input.Action is PromiseAction.Created or PromiseAction.Superseded)
        {
            var next = new CustomerPaymentPromise(party.TenantId, party.Id, source.Id, receivable, actor, name, head?.Id);
            if (head is not null)
            {
                var replaced = new CustomerPromiseRevision(head, previous, PromiseAction.Superseded, previous!.Amount, previous.PromisedFor,
                    previous.ContactId, receivable, input.Reason, actor, name, next.Id);
                head.Apply(replaced);
                // Release the partial unique index entry before inserting the replacement root, within this same transaction.
                await db.SaveChangesAsync(ct); db.CustomerPromiseRevisions.Add(replaced);
            }
            head = next; db.CustomerPaymentPromises.Add(head);
            previous = null;
        }
        var revision = new CustomerPromiseRevision(head!, previous, previous is null ? PromiseAction.Created : input.Action,
            amount, input.PromisedFor!.Value, source.Id, receivable, input.Reason, actor, name);
        head!.Apply(revision); db.CustomerPromiseRevisions.Add(revision); return head;
    }

    private static DateTimeOffset ParseInstant(string text)
    {
        if (text is null || !Regex.IsMatch(text, @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$", RegexOptions.CultureInvariant) ||
            !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant)) throw new ArgumentException("Temas zamanı saat dilimi/offset taşımalıdır.");
        return DateTimeOffset.FromUnixTimeSeconds(instant.ToUnixTimeSeconds());
    }
    private static CustomerWorkInput Normalize(CustomerWorkInput input) => input with {
        Contact = input.Contact is { } c ? c with { ContactedAt = ParseInstant(c.ContactedAt).ToString("O", CultureInfo.InvariantCulture), Note = Text(c.Note, 2000) } : null,
        Promise = input.Promise is { } p ? p with { Reason = Text(p.Reason, 500), Amount = p.Amount is { } a ? decimal.Parse(a.ToString("G29", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture) : null } : null,
        FollowUp = input.FollowUp is { } f ? f with { Reason = Text(f.Reason, 500), Instruction = f.Instruction?.Trim(), CompletionNote = f.CompletionNote?.Trim() } : null
    };
}
