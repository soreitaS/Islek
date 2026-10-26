using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCashCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "cash_counts",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    expected_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    counted_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    difference = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    movement_revision = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_counts", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_cash_count_amount", "counted_amount BETWEEN 0 AND 1000000000 AND difference = counted_amount - expected_amount");
                    table.CheckConstraint("ck_cash_count_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND revision > 0");
                    table.CheckConstraint("ck_cash_count_reason", "difference = 0 OR (reason IS NOT NULL AND btrim(reason) <> '')");
                    table.ForeignKey(
                        name: "FK_cash_counts_financial_accounts_tenant_id_account_id",
                        columns: x => new { x.tenant_id, x.account_id },
                        principalSchema: "islek",
                        principalTable: "financial_accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cash_counts_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cash_counts_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cash_count_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cash_count_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_cash_count_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_cash_count_outbox_cash_counts_tenant_id_cash_count_id",
                        columns: x => new { x.tenant_id, x.cash_count_id },
                        principalSchema: "islek",
                        principalTable: "cash_counts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_cash_count_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_cash_count_outbox_tenant_id_cash_count_id",
                schema: "islek",
                table: "cash_count_outbox",
                columns: new[] { "tenant_id", "cash_count_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cash_counts_tenant_id_account_id_operation_date_revision",
                schema: "islek",
                table: "cash_counts",
                columns: new[] { "tenant_id", "account_id", "operation_date", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_cash_counts_tenant_id_created_by_user_id",
                schema: "islek",
                table: "cash_counts",
                columns: new[] { "tenant_id", "created_by_user_id" });
            migrationBuilder.Sql("""
                ALTER TABLE islek.cash_counts ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.cash_counts FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.cash_counts
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                ALTER TABLE islek.cash_count_outbox ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.cash_count_outbox FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.cash_count_outbox
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cash_count_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "cash_counts",
                schema: "islek");
        }
    }
}
