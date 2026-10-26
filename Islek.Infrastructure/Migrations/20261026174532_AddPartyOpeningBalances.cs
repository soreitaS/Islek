using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyOpeningBalances : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AddColumn<Guid>(
                name: "opening_balance_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "party_opening_balances",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    balance = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    movement_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_party_opening_balances", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_party_opening_balances_tenant_id_id_party_id", x => new { x.tenant_id, x.id, x.party_id });
                    table.CheckConstraint("ck_party_opening_amount", "balance BETWEEN -1000000000 AND 1000000000 AND movement_amount <> 0 AND side IN ('Customer', 'Supplier')");
                    table.CheckConstraint("ck_party_opening_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND revision > 0 AND sequence > 0");
                    table.CheckConstraint("ck_party_opening_text", "btrim(reason) <> ''");
                    table.ForeignKey(
                        name: "FK_party_opening_balances_memberships_tenant_id_created_by_use~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_party_opening_balances_parties_tenant_id_party_id",
                        columns: x => new { x.tenant_id, x.party_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_party_opening_balances_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "party_opening_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    opening_balance_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_party_opening_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_party_opening_outbox_party_opening_balances_tenant_id_openi~",
                        columns: x => new { x.tenant_id, x.opening_balance_id },
                        principalSchema: "islek",
                        principalTable: "party_opening_balances",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_party_opening_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_opening_balance_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "opening_balance_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_opening_balance_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "opening_balance_id", "party_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(opening_balance_id IS NULL AND (((purchase_return_id IS NULL AND receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0) OR (purchase_return_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0)) AND supplier_refund_id IS NULL OR (supplier_refund_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND amount < 0))) OR (opening_balance_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND supplier_refund_id IS NULL AND amount <> 0)");

            migrationBuilder.CreateIndex(
                name: "IX_party_opening_balances_tenant_id_created_by_user_id",
                schema: "islek",
                table: "party_opening_balances",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_party_opening_balances_tenant_id_party_id_side_revision",
                schema: "islek",
                table: "party_opening_balances",
                columns: new[] { "tenant_id", "party_id", "side", "revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_opening_balances_tenant_id_year_sequence",
                schema: "islek",
                table: "party_opening_balances",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_opening_outbox_tenant_id_opening_balance_id",
                schema: "islek",
                table: "party_opening_outbox",
                columns: new[] { "tenant_id", "opening_balance_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_party_movements_party_opening_balances_tenant_id_opening_ba~",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "opening_balance_id", "party_id" },
                principalSchema: "islek",
                principalTable: "party_opening_balances",
                principalColumns: new[] { "tenant_id", "id", "party_id" },
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                ALTER TABLE islek.party_opening_balances ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.party_opening_balances FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.party_opening_balances
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                ALTER TABLE islek.party_opening_outbox ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.party_opening_outbox FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.party_opening_outbox
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_party_movements_party_opening_balances_tenant_id_opening_ba~",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropTable(
                name: "party_opening_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "party_opening_balances",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_opening_balance_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_opening_balance_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropColumn(
                name: "opening_balance_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "((purchase_return_id IS NULL AND receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0) OR (purchase_return_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0)) AND supplier_refund_id IS NULL OR (supplier_refund_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND amount < 0)");
        }
    }
}
