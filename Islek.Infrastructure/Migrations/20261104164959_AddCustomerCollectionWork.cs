using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerCollectionWork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_contacts",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contacted_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_contacts", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_customer_contacts_tenant_id_id_customer_id", x => new { x.tenant_id, x.id, x.customer_id });
                    table.CheckConstraint("ck_contact_kind", "channel IN ('Phone','WhatsApp','InPerson','Other') AND outcome IN ('Reached','NoAnswer','Busy','WrongContact','Other')");
                    table.CheckConstraint("ck_contact_text", "btrim(note) <> ''");
                    table.ForeignKey(
                        name: "FK_customer_contacts_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_contacts_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_contacts_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_work_commands",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_json = table.Column<string>(type: "jsonb", nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false),
                    previous_follow_up_json = table.Column<string>(type: "jsonb", nullable: true),
                    work_revision = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_work_commands", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_customer_work_commands_memberships_tenant_id_created_by_use~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_work_commands_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_work_commands_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_work_states",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_work_states", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_work_revision", "revision > 0");
                    table.ForeignKey(
                        name: "FK_customer_work_states_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_work_states_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_payment_promises",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_receivable_at_record = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    replaces_promise_id = table.Column<Guid>(type: "uuid", nullable: true),
                    current_revision = table.Column<int>(type: "integer", nullable: false),
                    current_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_payment_promises", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_customer_payment_promises_tenant_id_id_customer_id", x => new { x.tenant_id, x.id, x.customer_id });
                    table.CheckConstraint("ck_promise_head", "current_revision > 0 AND customer_receivable_at_record > 0 AND current_status IN ('Active','Cancelled','Superseded','Closed')");
                    table.ForeignKey(
                        name: "FK_customer_payment_promises_customer_contacts_tenant_id_conta~",
                        columns: x => new { x.tenant_id, x.contact_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_contacts",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_payment_promises_customer_payment_promises_tenant_~",
                        columns: x => new { x.tenant_id, x.replaces_promise_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_payment_promises",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_payment_promises_memberships_tenant_id_created_by_~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_payment_promises_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_payment_promises_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_follow_ups",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    promise_id = table.Column<Guid>(type: "uuid", nullable: true),
                    follow_up_on = table.Column<DateOnly>(type: "date", nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    instruction = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    completed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    completion_outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    completion_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_follow_ups", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_follow_up", "revision > 0 AND btrim(instruction) <> '' AND action IN ('Call','WhatsApp','Visit','Other') AND follow_up_on BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
                    table.CheckConstraint("ck_follow_up_completion", "(completed_at_utc IS NULL AND completed_by_user_id IS NULL AND completion_outcome IS NULL AND completion_note IS NULL) OR (completed_at_utc IS NOT NULL AND completed_by_user_id IS NOT NULL AND completion_outcome IN ('Contacted','NoAnswer','NoFurtherAction','Other') AND completion_note IS NOT NULL AND btrim(completion_note) <> '')");
                    table.ForeignKey(
                        name: "FK_customer_follow_ups_customer_contacts_tenant_id_contact_id_~",
                        columns: x => new { x.tenant_id, x.contact_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_contacts",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_follow_ups_customer_payment_promises_tenant_id_pro~",
                        columns: x => new { x.tenant_id, x.promise_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_payment_promises",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_follow_ups_memberships_tenant_id_completed_by_user~",
                        columns: x => new { x.tenant_id, x.completed_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_follow_ups_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_follow_ups_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_follow_ups_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "customer_promise_revisions",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    promise_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    previous_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    previous_promised_for = table.Column<DateOnly>(type: "date", nullable: true),
                    promised_for = table.Column<DateOnly>(type: "date", nullable: false),
                    previous_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    previous_contact_id = table.Column<Guid>(type: "uuid", nullable: true),
                    contact_id = table.Column<Guid>(type: "uuid", nullable: false),
                    replaced_by_promise_id = table.Column<Guid>(type: "uuid", nullable: true),
                    customer_receivable_at_change = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_promise_revisions", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_promise_day", "promised_for BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
                    table.CheckConstraint("ck_promise_previous", "(revision = 1 AND action = 'Created' AND previous_amount IS NULL AND previous_promised_for IS NULL AND previous_status IS NULL AND previous_contact_id IS NULL) OR (revision > 1 AND action <> 'Created' AND previous_amount IS NOT NULL AND previous_promised_for IS NOT NULL AND previous_status = 'Active' AND previous_contact_id IS NOT NULL)");
                    table.CheckConstraint("ck_promise_revision", "revision > 0 AND amount > 0 AND amount <= 1000000000 AND btrim(reason) <> ''");
                    table.CheckConstraint("ck_promise_transition", "(action IN ('Created','Corrected','Rescheduled') AND status = 'Active' AND replaced_by_promise_id IS NULL) OR (action = 'Cancelled' AND status = 'Cancelled' AND replaced_by_promise_id IS NULL) OR (action = 'Closed' AND status = 'Closed' AND replaced_by_promise_id IS NULL) OR (action = 'Superseded' AND status = 'Superseded' AND replaced_by_promise_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_customer_promise_revisions_customer_contacts_tenant_id_cont~",
                        columns: x => new { x.tenant_id, x.contact_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_contacts",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_promise_revisions_customer_contacts_tenant_id_prev~",
                        columns: x => new { x.tenant_id, x.previous_contact_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_contacts",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_promise_revisions_customer_payment_promises_tenant~",
                        columns: x => new { x.tenant_id, x.promise_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_payment_promises",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_promise_revisions_customer_payment_promises_tenan~1",
                        columns: x => new { x.tenant_id, x.replaced_by_promise_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_payment_promises",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_promise_revisions_memberships_tenant_id_created_by~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_promise_revisions_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_promise_revisions_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_customer_contacts_tenant_id_created_by_user_id",
                schema: "islek",
                table: "customer_contacts",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_contacts_tenant_id_customer_id_contacted_at_utc_id",
                schema: "islek",
                table: "customer_contacts",
                columns: new[] { "tenant_id", "customer_id", "contacted_at_utc", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_follow_ups_tenant_id_completed_by_user_id",
                schema: "islek",
                table: "customer_follow_ups",
                columns: new[] { "tenant_id", "completed_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_follow_ups_tenant_id_contact_id_customer_id",
                schema: "islek",
                table: "customer_follow_ups",
                columns: new[] { "tenant_id", "contact_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_follow_ups_tenant_id_created_by_user_id",
                schema: "islek",
                table: "customer_follow_ups",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_follow_ups_tenant_id_customer_id",
                schema: "islek",
                table: "customer_follow_ups",
                columns: new[] { "tenant_id", "customer_id" },
                unique: true,
                filter: "completed_at_utc IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_customer_follow_ups_tenant_id_promise_id_customer_id",
                schema: "islek",
                table: "customer_follow_ups",
                columns: new[] { "tenant_id", "promise_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_payment_promises_tenant_id_contact_id",
                schema: "islek",
                table: "customer_payment_promises",
                columns: new[] { "tenant_id", "contact_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_payment_promises_tenant_id_contact_id_customer_id",
                schema: "islek",
                table: "customer_payment_promises",
                columns: new[] { "tenant_id", "contact_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_payment_promises_tenant_id_created_by_user_id",
                schema: "islek",
                table: "customer_payment_promises",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_payment_promises_tenant_id_customer_id",
                schema: "islek",
                table: "customer_payment_promises",
                columns: new[] { "tenant_id", "customer_id" },
                unique: true,
                filter: "current_status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_customer_payment_promises_tenant_id_replaces_promise_id_cus~",
                schema: "islek",
                table: "customer_payment_promises",
                columns: new[] { "tenant_id", "replaces_promise_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_promise_revisions_tenant_id_contact_id_customer_id",
                schema: "islek",
                table: "customer_promise_revisions",
                columns: new[] { "tenant_id", "contact_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_promise_revisions_tenant_id_created_by_user_id",
                schema: "islek",
                table: "customer_promise_revisions",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_promise_revisions_tenant_id_customer_id",
                schema: "islek",
                table: "customer_promise_revisions",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_promise_revisions_tenant_id_previous_contact_id_cu~",
                schema: "islek",
                table: "customer_promise_revisions",
                columns: new[] { "tenant_id", "previous_contact_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_promise_revisions_tenant_id_promise_id_customer_id",
                schema: "islek",
                table: "customer_promise_revisions",
                columns: new[] { "tenant_id", "promise_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_promise_revisions_tenant_id_promise_id_revision",
                schema: "islek",
                table: "customer_promise_revisions",
                columns: new[] { "tenant_id", "promise_id", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_promise_revisions_tenant_id_replaced_by_promise_id~",
                schema: "islek",
                table: "customer_promise_revisions",
                columns: new[] { "tenant_id", "replaced_by_promise_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_work_commands_tenant_id_created_by_user_id",
                schema: "islek",
                table: "customer_work_commands",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_work_commands_tenant_id_customer_id_work_revision",
                schema: "islek",
                table: "customer_work_commands",
                columns: new[] { "tenant_id", "customer_id", "work_revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_work_states_tenant_id_customer_id",
                schema: "islek",
                table: "customer_work_states",
                columns: new[] { "tenant_id", "customer_id" },
                unique: true);
            foreach (var table in new[] { "customer_work_states", "customer_contacts", "customer_payment_promises", "customer_promise_revisions", "customer_follow_ups", "customer_work_commands" })
                migrationBuilder.Sql($"""
                    ALTER TABLE islek.{table} ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE islek.{table} FORCE ROW LEVEL SECURITY;
                    CREATE POLICY tenant_isolation ON islek.{table}
                        USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                        WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                    """);
            migrationBuilder.Sql("""
                CREATE FUNCTION islek.reject_customer_work_history_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Customer work history is immutable' USING ERRCODE = '55000'; END; $$;
                CREATE TRIGGER customer_contacts_immutable BEFORE UPDATE OR DELETE ON islek.customer_contacts
                    FOR EACH ROW EXECUTE FUNCTION islek.reject_customer_work_history_change();
                CREATE TRIGGER customer_promise_revisions_immutable BEFORE UPDATE OR DELETE ON islek.customer_promise_revisions
                    FOR EACH ROW EXECUTE FUNCTION islek.reject_customer_work_history_change();
                CREATE TRIGGER customer_work_commands_immutable BEFORE UPDATE OR DELETE ON islek.customer_work_commands
                    FOR EACH ROW EXECUTE FUNCTION islek.reject_customer_work_history_change();
                CREATE FUNCTION islek.check_customer_promise_history() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE promise uuid; tenant uuid; head record; latest record; previous record;
                BEGIN
                    tenant := NEW.tenant_id;
                    IF TG_TABLE_NAME = 'customer_payment_promises' THEN promise := NEW.id; ELSE promise := NEW.promise_id; END IF;
                    SELECT * INTO head FROM islek.customer_payment_promises WHERE tenant_id = tenant AND id = promise;
                    SELECT * INTO latest FROM islek.customer_promise_revisions WHERE tenant_id = tenant AND promise_id = promise ORDER BY revision DESC LIMIT 1;
                    IF latest.id IS NULL OR head.current_revision <> latest.revision OR head.current_status <> latest.status
                        OR head.current_revision <> (SELECT count(*) FROM islek.customer_promise_revisions WHERE tenant_id = tenant AND promise_id = promise)
                    THEN RAISE EXCEPTION 'Promise head and history disagree' USING ERRCODE = '23514'; END IF;
                    IF TG_TABLE_NAME = 'customer_promise_revisions' THEN
                        IF NEW.revision > 1 THEN
                        SELECT * INTO previous FROM islek.customer_promise_revisions WHERE tenant_id = tenant AND promise_id = promise AND revision = NEW.revision - 1;
                        IF NEW.previous_amount IS DISTINCT FROM previous.amount OR NEW.previous_promised_for IS DISTINCT FROM previous.promised_for
                            OR NEW.previous_status IS DISTINCT FROM previous.status OR NEW.previous_contact_id IS DISTINCT FROM previous.contact_id
                        THEN RAISE EXCEPTION 'Promise previous values disagree' USING ERRCODE = '23514'; END IF;
                        END IF;
                    END IF;
                    RETURN NULL;
                END; $$;
                CREATE CONSTRAINT TRIGGER customer_promise_head_consistency AFTER INSERT OR UPDATE ON islek.customer_payment_promises
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION islek.check_customer_promise_history();
                CREATE CONSTRAINT TRIGGER customer_promise_history_consistency AFTER INSERT ON islek.customer_promise_revisions
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION islek.check_customer_promise_history();
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_follow_ups",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "customer_promise_revisions",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "customer_work_commands",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "customer_work_states",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "customer_payment_promises",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "customer_contacts",
                schema: "islek");
            migrationBuilder.Sql("DROP FUNCTION islek.reject_customer_work_history_change(); DROP FUNCTION islek.check_customer_promise_history();");
        }
    }
}
