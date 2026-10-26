using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCashierSalesPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_memberships_role",
                schema: "islek",
                table: "memberships");

            migrationBuilder.AddColumn<bool>(
                name: "can_change_sale_prices",
                schema: "islek",
                table: "memberships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "can_collect_payments",
                schema: "islek",
                table: "memberships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "can_refund_sales",
                schema: "islek",
                table: "memberships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "can_return_sales",
                schema: "islek",
                table: "memberships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "can_sell_on_credit",
                schema: "islek",
                table: "memberships",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "max_discount_percent",
                schema: "islek",
                table: "memberships",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "membership_access_changes",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    membership_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    before_json = table.Column<string>(type: "jsonb", nullable: false),
                    after_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_membership_access_changes", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_membership_access_changes_memberships_tenant_id_created_by_~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_membership_access_changes_memberships_tenant_id_membership_~",
                        columns: x => new { x.tenant_id, x.membership_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_membership_access_changes_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_memberships_role",
                schema: "islek",
                table: "memberships",
                sql: "role IN ('Owner', 'Employee', 'Cashier')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_memberships_sales_access",
                schema: "islek",
                table: "memberships",
                sql: "max_discount_percent BETWEEN 0 AND 100 AND (role <> 'Employee' OR (NOT can_collect_payments AND NOT can_sell_on_credit AND NOT can_return_sales AND NOT can_refund_sales AND NOT can_change_sale_prices AND max_discount_percent = 0)) AND (role <> 'Cashier' OR can_collect_payments OR can_sell_on_credit)");

            migrationBuilder.CreateIndex(
                name: "IX_membership_access_changes_tenant_id_created_by_user_id",
                schema: "islek",
                table: "membership_access_changes",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_membership_access_changes_tenant_id_membership_id_created_a~",
                schema: "islek",
                table: "membership_access_changes",
                columns: new[] { "tenant_id", "membership_id", "created_at_utc" });
            migrationBuilder.Sql("""
                ALTER TABLE islek.membership_access_changes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.membership_access_changes FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.membership_access_changes
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "membership_access_changes",
                schema: "islek");

            migrationBuilder.DropCheckConstraint(
                name: "ck_memberships_role",
                schema: "islek",
                table: "memberships");

            migrationBuilder.DropCheckConstraint(
                name: "ck_memberships_sales_access",
                schema: "islek",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "can_change_sale_prices",
                schema: "islek",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "can_collect_payments",
                schema: "islek",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "can_refund_sales",
                schema: "islek",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "can_return_sales",
                schema: "islek",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "can_sell_on_credit",
                schema: "islek",
                table: "memberships");

            migrationBuilder.DropColumn(
                name: "max_discount_percent",
                schema: "islek",
                table: "memberships");

            migrationBuilder.AddCheckConstraint(
                name: "ck_memberships_role",
                schema: "islek",
                table: "memberships",
                sql: "role IN ('Owner', 'Employee')");
        }
    }
}
