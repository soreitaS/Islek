using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleDueDateChanges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sale_due_date_changes",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    previous_due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sale_due_date_changes", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_due_change_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND (due_date IS NULL OR (due_date >= operation_date AND due_date <= DATE '2100-12-31'))");
                    table.CheckConstraint("ck_due_change_values", "revision > 0 AND btrim(reason) <> '' AND due_date IS DISTINCT FROM previous_due_date");
                    table.ForeignKey(
                        name: "FK_sale_due_date_changes_memberships_tenant_id_created_by_user~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_due_date_changes_sales_tenant_id_sale_id",
                        columns: x => new { x.tenant_id, x.sale_id },
                        principalSchema: "islek",
                        principalTable: "sales",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_due_date_changes_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sale_due_date_changes_tenant_id_created_by_user_id",
                schema: "islek",
                table: "sale_due_date_changes",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_due_date_changes_tenant_id_sale_id_revision",
                schema: "islek",
                table: "sale_due_date_changes",
                columns: new[] { "tenant_id", "sale_id", "revision" },
                unique: true);
            migrationBuilder.Sql("""
                ALTER TABLE islek.sale_due_date_changes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.sale_due_date_changes FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.sale_due_date_changes
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sale_due_date_changes",
                schema: "islek");
        }
    }
}
