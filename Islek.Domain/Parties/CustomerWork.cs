using Islek.Domain.Common;
using Islek.Domain.Purchasing;

namespace Islek.Domain.Parties;

public enum ContactChannel { Phone, WhatsApp, InPerson, Other }
public enum ContactOutcome { Reached, NoAnswer, Busy, WrongContact, Other }
public enum PromiseStatus { Active, Cancelled, Superseded, Closed }
public enum PromiseAction { Created, Corrected, Rescheduled, Cancelled, Superseded, Closed }
public enum FollowUpAction { Call, WhatsApp, Visit, Other }
public enum FollowUpOutcome { Contacted, NoAnswer, NoFurtherAction, Other }

public sealed class CustomerWorkState : TenantEntity
{
    public Guid CustomerId { get; private set; }
    public int Revision { get; private set; }
    private CustomerWorkState() { }
    public CustomerWorkState(Guid tenant, Guid customer) { Id = Guid.NewGuid(); TenantId = RequireId(tenant); CustomerId = RequireId(customer); }
    public void Advance() => Revision = checked(Revision + 1);
}

public sealed class CustomerContact : PostedEntity
{
    public Guid CustomerId { get; private set; }
    public DateTimeOffset ContactedAtUtc { get; private set; }
    public ContactChannel Channel { get; private set; }
    public ContactOutcome Outcome { get; private set; }
    public string Note { get; private set; } = "";
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = "";
    private CustomerContact() { }
    public CustomerContact(Guid tenant, Guid customer, DateTimeOffset at, ContactChannel channel, ContactOutcome outcome, string note, Guid actor, string name)
    {
        if (!Enum.IsDefined(channel) || !Enum.IsDefined(outcome)) throw new ArgumentException("Geçersiz temas kanalı veya sonucu.");
        Id = Guid.NewGuid(); TenantId = RequireId(tenant); CustomerId = RequireId(customer); ContactedAtUtc = at.ToUniversalTime();
        Channel = channel; Outcome = outcome; Note = RequireText(note, 2000); CreatedByUserId = RequireId(actor); CreatedByName = RequireText(name, 200);
    }
}

public sealed class CustomerPaymentPromise : TenantEntity
{
    public Guid CustomerId { get; private set; }
    public Guid ContactId { get; private set; }
    public decimal CustomerReceivableAtRecord { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = "";
    public Guid? ReplacesPromiseId { get; private set; }
    public int CurrentRevision { get; private set; }
    public PromiseStatus CurrentStatus { get; private set; }
    private CustomerPaymentPromise() { }
    public CustomerPaymentPromise(Guid tenant, Guid customer, Guid contact, decimal receivable, Guid actor, string name, Guid? replaces = null)
    {
        Id = Guid.NewGuid(); TenantId = RequireId(tenant); CustomerId = RequireId(customer); ContactId = RequireId(contact);
        CustomerReceivableAtRecord = receivable; CreatedByUserId = RequireId(actor); CreatedByName = RequireText(name, 200); ReplacesPromiseId = replaces;
    }
    public void Apply(CustomerPromiseRevision revision)
    {
        if (revision.PromiseId != Id || revision.TenantId != TenantId || revision.Revision != CurrentRevision + 1)
            throw new InvalidOperationException("Ödeme sözü revizyonu geçersiz.");
        CurrentRevision = revision.Revision; CurrentStatus = revision.Status;
    }
}

public sealed class CustomerPromiseRevision : PostedEntity
{
    public Guid CustomerId { get; private set; }
    public Guid PromiseId { get; private set; }
    public int Revision { get; private set; }
    public PromiseAction Action { get; private set; }
    public decimal? PreviousAmount { get; private set; }
    public decimal Amount { get; private set; }
    public DateOnly? PreviousPromisedFor { get; private set; }
    public DateOnly PromisedFor { get; private set; }
    public PromiseStatus? PreviousStatus { get; private set; }
    public PromiseStatus Status { get; private set; }
    public Guid? PreviousContactId { get; private set; }
    public Guid ContactId { get; private set; }
    public Guid? ReplacedByPromiseId { get; private set; }
    public decimal? CustomerReceivableAtChange { get; private set; }
    public string Reason { get; private set; } = "";
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = "";
    private CustomerPromiseRevision() { }
    public CustomerPromiseRevision(CustomerPaymentPromise promise, CustomerPromiseRevision? previous, PromiseAction action,
        decimal amount, DateOnly day, Guid contact, decimal? receivable, string reason, Guid actor, string name, Guid? replacedBy = null)
    {
        if (amount is <= 0 or > 1000000000 || decimal.Round(amount, 2) != amount || !Enum.IsDefined(action)) throw new ArgumentException("Söz tutarı veya işlem türü geçersiz.");
        Id = Guid.NewGuid(); TenantId = promise.TenantId; CustomerId = promise.CustomerId; PromiseId = promise.Id; Revision = checked(promise.CurrentRevision + 1);
        Action = action; PreviousAmount = previous?.Amount; Amount = amount; PreviousPromisedFor = previous?.PromisedFor; PromisedFor = day;
        PreviousStatus = previous?.Status; Status = action switch { PromiseAction.Cancelled => PromiseStatus.Cancelled,
            PromiseAction.Closed => PromiseStatus.Closed, PromiseAction.Superseded => PromiseStatus.Superseded, _ => PromiseStatus.Active };
        PreviousContactId = previous?.ContactId; ContactId = RequireId(contact); ReplacedByPromiseId = replacedBy;
        CustomerReceivableAtChange = receivable; Reason = RequireText(reason, 500); CreatedByUserId = RequireId(actor); CreatedByName = RequireText(name, 200);
    }
}

public sealed class CustomerFollowUp : TenantEntity
{
    public Guid CustomerId { get; private set; }
    public Guid? ContactId { get; private set; }
    public Guid? PromiseId { get; private set; }
    public DateOnly FollowUpOn { get; private set; }
    public FollowUpAction Action { get; private set; }
    public string Instruction { get; private set; } = "";
    public int Revision { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public Guid? CompletedByUserId { get; private set; }
    public FollowUpOutcome? CompletionOutcome { get; private set; }
    public string? CompletionNote { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string CreatedByName { get; private set; } = "";
    private CustomerFollowUp() { }
    public CustomerFollowUp(Guid tenant, Guid customer, Guid actor, string name)
    { Id = Guid.NewGuid(); TenantId = RequireId(tenant); CustomerId = RequireId(customer); CreatedByUserId = RequireId(actor); CreatedByName = RequireText(name, 200); }
    public void Plan(DateOnly day, FollowUpAction action, string instruction, Guid? contact, Guid? promise)
    {
        if (CompletedAtUtc.HasValue || !Enum.IsDefined(action)) throw new ArgumentException("Takip işi değiştirilemez.");
        FollowUpOn = day; Action = action; Instruction = RequireText(instruction, 500); ContactId = contact; PromiseId = promise; Revision = checked(Revision + 1);
    }
    public void Complete(DateTimeOffset now, Guid actor, FollowUpOutcome outcome, string note)
    {
        if (CompletedAtUtc.HasValue || !Enum.IsDefined(outcome)) throw new ArgumentException("Takip zaten tamamlanmış veya sonucu geçersiz.");
        CompletedAtUtc = now; CompletedByUserId = actor; CompletionOutcome = outcome; CompletionNote = RequireText(note, 500); Revision = checked(Revision + 1);
    }
}

public sealed class CustomerWorkCommand : PostedEntity
{
    public Guid CustomerId { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public string RequestHash { get; private set; } = "";
    public string RequestJson { get; private set; } = "";
    public string ResultJson { get; private set; } = "";
    public string? PreviousFollowUpJson { get; private set; }
    public int WorkRevision { get; private set; }
    private CustomerWorkCommand() { }
    public CustomerWorkCommand(Guid key, Guid tenant, Guid customer, Guid actor, string hash, string request, string result, int revision, string? previousFollowUp)
    {
        Id = RequireId(key); TenantId = RequireId(tenant); CustomerId = RequireId(customer); CreatedByUserId = RequireId(actor);
        RequestHash = RequireText(hash, 64); RequestJson = request; ResultJson = result; WorkRevision = revision; PreviousFollowUpJson = previousFollowUp;
    }
}
