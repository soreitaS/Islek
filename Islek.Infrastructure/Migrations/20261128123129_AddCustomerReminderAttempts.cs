using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerReminderAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "customer_reminder_attempts",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    open_requested_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    user_reported_sent_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_reminder_attempts", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_reminder_attempt_event", "(open_requested_at_utc IS NOT NULL OR user_reported_sent_at_utc IS NOT NULL) AND (open_requested_at_utc IS NULL OR user_reported_sent_at_utc IS NULL OR user_reported_sent_at_utc >= open_requested_at_utc)");
                    table.ForeignKey(
                        name: "FK_customer_reminder_attempts_memberships_tenant_id_created_by~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_reminder_attempts_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_reminder_attempts_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_customer_reminder_attempts_tenant_id_created_by_user_id",
                schema: "islek",
                table: "customer_reminder_attempts",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_reminder_attempts_tenant_id_customer_id_created_at~",
                schema: "islek",
                table: "customer_reminder_attempts",
                columns: new[] { "tenant_id", "customer_id", "created_at_utc", "id" });

            migrationBuilder.Sql("""
                ALTER TABLE islek.customer_reminder_attempts ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.customer_reminder_attempts FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.customer_reminder_attempts
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_reminder_attempts",
                schema: "islek");
        }
    }
}
