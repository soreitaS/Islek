using System.Text.RegularExpressions;
using Islek.Domain.Common;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Islek.Infrastructure.Persistence;

internal static class WorkMapping
{
    public static void Map<T>(EntityTypeBuilder<T> b, string table) where T : TenantEntity
    {
        b.ToTable(table); EntityMapping.TenantOwned(b);
        foreach (var p in b.Metadata.GetProperties())
        {
            if (p.Name is "Id" or "TenantId" or "Version" or "CreatedAtUtc" or "UpdatedAtUtc") continue;
            p.SetColumnName(Regex.Replace(p.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
            var type = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
            if (type == typeof(decimal)) { p.SetPrecision(24); p.SetScale(2); }
            if (type.IsEnum) b.Property(p.Name).HasConversion<string>().HasMaxLength(32);
        }
        b.HasOne<Party>().WithMany().HasForeignKey("TenantId", "CustomerId").OnDelete(DeleteBehavior.Restrict);
    }
    public static void Actor<T>(EntityTypeBuilder<T> b) where T : TenantEntity => b.HasOne<TenantMembership>().WithMany()
        .HasForeignKey("TenantId", "CreatedByUserId").HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
}
internal sealed class CustomerReminderAttemptConfiguration : IEntityTypeConfiguration<CustomerReminderAttempt>
{
    public void Configure(EntityTypeBuilder<CustomerReminderAttempt> b)
    {
        WorkMapping.Map(b, "customer_reminder_attempts");
        WorkMapping.Actor(b);
        b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.CustomerId, x.CreatedAtUtc, x.Id });
        b.ToTable(t => t.HasCheckConstraint("ck_reminder_attempt_event",
            "(open_requested_at_utc IS NOT NULL OR user_reported_sent_at_utc IS NOT NULL) AND " +
            "(open_requested_at_utc IS NULL OR user_reported_sent_at_utc IS NULL OR user_reported_sent_at_utc >= open_requested_at_utc)"));
    }
}
internal sealed class CustomerWorkStateConfiguration : IEntityTypeConfiguration<CustomerWorkState>
{
    public void Configure(EntityTypeBuilder<CustomerWorkState> b)
    { WorkMapping.Map(b, "customer_work_states"); b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique(); b.ToTable(t => t.HasCheckConstraint("ck_work_revision", "revision > 0")); }
}
internal sealed class CustomerContactConfiguration : IEntityTypeConfiguration<CustomerContact>
{
    public void Configure(EntityTypeBuilder<CustomerContact> b)
    {
        WorkMapping.Map(b, "customer_contacts"); WorkMapping.Actor(b);
        b.Property(x => x.Note).HasMaxLength(2000); b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.CustomerId });
        b.HasIndex(x => new { x.TenantId, x.CustomerId, x.ContactedAtUtc, x.Id });
        b.ToTable(t => {
            t.HasCheckConstraint("ck_contact_text", "btrim(note) <> ''");
            t.HasCheckConstraint("ck_contact_kind", "channel IN ('Phone','WhatsApp','InPerson','Other') AND outcome IN ('Reached','NoAnswer','Busy','WrongContact','Other')");
        });
    }
}
internal sealed class CustomerPaymentPromiseConfiguration : IEntityTypeConfiguration<CustomerPaymentPromise>
{
    public void Configure(EntityTypeBuilder<CustomerPaymentPromise> b)
    {
        WorkMapping.Map(b, "customer_payment_promises"); WorkMapping.Actor(b);
        b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.CustomerId });
        b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique().HasFilter("current_status = 'Active'");
        b.HasIndex(x => new { x.TenantId, x.ContactId }).IsUnique();
        b.HasOne<CustomerContact>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.ContactId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerPaymentPromise>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.ReplacesPromiseId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("ck_promise_head", "current_revision > 0 AND customer_receivable_at_record > 0 AND current_status IN ('Active','Cancelled','Superseded','Closed')"));
    }
}
internal sealed class CustomerPromiseRevisionConfiguration : IEntityTypeConfiguration<CustomerPromiseRevision>
{
    public void Configure(EntityTypeBuilder<CustomerPromiseRevision> b)
    {
        WorkMapping.Map(b, "customer_promise_revisions"); WorkMapping.Actor(b);
        b.Property(x => x.Reason).HasMaxLength(500); b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.PromiseId, x.Revision }).IsUnique();
        b.HasOne<CustomerPaymentPromise>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.PromiseId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerPaymentPromise>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.ReplacedByPromiseId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerContact>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.ContactId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerContact>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.PreviousContactId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_promise_revision", "revision > 0 AND amount > 0 AND amount <= 1000000000 AND btrim(reason) <> ''");
            t.HasCheckConstraint("ck_promise_day", "promised_for BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
            t.HasCheckConstraint("ck_promise_previous", "(revision = 1 AND action = 'Created' AND previous_amount IS NULL AND previous_promised_for IS NULL AND previous_status IS NULL AND previous_contact_id IS NULL) OR (revision > 1 AND action <> 'Created' AND previous_amount IS NOT NULL AND previous_promised_for IS NOT NULL AND previous_status = 'Active' AND previous_contact_id IS NOT NULL)");
            t.HasCheckConstraint("ck_promise_transition", "(action IN ('Created','Corrected','Rescheduled') AND status = 'Active' AND replaced_by_promise_id IS NULL) OR (action = 'Cancelled' AND status = 'Cancelled' AND replaced_by_promise_id IS NULL) OR (action = 'Closed' AND status = 'Closed' AND replaced_by_promise_id IS NULL) OR (action = 'Superseded' AND status = 'Superseded' AND replaced_by_promise_id IS NOT NULL)");
        });
    }
}
internal sealed class CustomerFollowUpConfiguration : IEntityTypeConfiguration<CustomerFollowUp>
{
    public void Configure(EntityTypeBuilder<CustomerFollowUp> b)
    {
        WorkMapping.Map(b, "customer_follow_ups"); WorkMapping.Actor(b);
        b.Property(x => x.Instruction).HasMaxLength(500); b.Property(x => x.CompletionNote).HasMaxLength(500); b.Property(x => x.CreatedByName).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique().HasFilter("completed_at_utc IS NULL");
        b.HasOne<CustomerContact>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.ContactId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerPaymentPromise>().WithMany().HasForeignKey(x => new { x.TenantId, Id = x.PromiseId, x.CustomerId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TenantMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompletedByUserId }).HasPrincipalKey(x => new { x.TenantId, x.UserId }).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => {
            t.HasCheckConstraint("ck_follow_up", "revision > 0 AND btrim(instruction) <> '' AND action IN ('Call','WhatsApp','Visit','Other') AND follow_up_on BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
            t.HasCheckConstraint("ck_follow_up_completion", "(completed_at_utc IS NULL AND completed_by_user_id IS NULL AND completion_outcome IS NULL AND completion_note IS NULL) OR (completed_at_utc IS NOT NULL AND completed_by_user_id IS NOT NULL AND completion_outcome IN ('Contacted','NoAnswer','NoFurtherAction','Other') AND completion_note IS NOT NULL AND btrim(completion_note) <> '')");
        });
    }
}
internal sealed class CustomerWorkCommandConfiguration : IEntityTypeConfiguration<CustomerWorkCommand>
{
    public void Configure(EntityTypeBuilder<CustomerWorkCommand> b)
    {
        WorkMapping.Map(b, "customer_work_commands"); WorkMapping.Actor(b);
        b.Property(x => x.RequestHash).HasMaxLength(64);
        b.Property(x => x.RequestJson).HasColumnType("jsonb"); b.Property(x => x.ResultJson).HasColumnType("jsonb"); b.Property(x => x.PreviousFollowUpJson).HasColumnType("jsonb");
        b.HasIndex(x => new { x.TenantId, x.CustomerId, x.WorkRevision }).IsUnique();
    }
}
