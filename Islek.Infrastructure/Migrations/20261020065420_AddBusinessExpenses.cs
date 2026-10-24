using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.AddColumn<Guid>(
                name: "expense_id",
                schema: "islek",
                table: "account_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "business_expenses",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    account_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    currency_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_business_expenses", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_business_expenses_tenant_id_id_account_id", x => new { x.tenant_id, x.id, x.account_id });
                    table.CheckConstraint("ck_expense_amount", "amount > 0 AND amount <= 1000000000 AND currency_code = 'TRY'");
                    table.CheckConstraint("ck_expense_category", "category IN ('Rent','Electricity','Water','Internet','Shipping','Personnel','Maintenance','Other')");
                    table.CheckConstraint("ck_expense_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.CheckConstraint("ck_expense_description", "btrim(description) <> ''");
                    table.ForeignKey(
                        name: "FK_business_expenses_financial_accounts_tenant_id_account_id",
                        columns: x => new { x.tenant_id, x.account_id },
                        principalSchema: "islek",
                        principalTable: "financial_accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_business_expenses_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_business_expenses_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "expense_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expense_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_expense_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_expense_outbox_business_expenses_tenant_id_expense_id",
                        columns: x => new { x.tenant_id, x.expense_id },
                        principalSchema: "islek",
                        principalTable: "business_expenses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_expense_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_expense_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "expense_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_expense_id_account_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "expense_id", "account_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "(((((source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)) AND transfer_out_id IS NULL AND transfer_in_id IS NULL) OR (source = 'TransferOut' AND transfer_out_id IS NOT NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'TransferIn' AND transfer_in_id IS NOT NULL AND transfer_out_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0)) AND expense_id IS NULL) OR (source = 'BusinessExpense' AND expense_id IS NOT NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0)");

            migrationBuilder.CreateIndex(
                name: "IX_business_expenses_tenant_id_account_id",
                schema: "islek",
                table: "business_expenses",
                columns: new[] { "tenant_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_business_expenses_tenant_id_category_operation_date",
                schema: "islek",
                table: "business_expenses",
                columns: new[] { "tenant_id", "category", "operation_date" });

            migrationBuilder.CreateIndex(
                name: "IX_business_expenses_tenant_id_created_by_user_id",
                schema: "islek",
                table: "business_expenses",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_business_expenses_tenant_id_operation_date_id",
                schema: "islek",
                table: "business_expenses",
                columns: new[] { "tenant_id", "operation_date", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_business_expenses_tenant_id_year_sequence",
                schema: "islek",
                table: "business_expenses",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_expense_outbox_tenant_id_expense_id",
                schema: "islek",
                table: "expense_outbox",
                columns: new[] { "tenant_id", "expense_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_account_movements_business_expenses_tenant_id_expense_id_ac~",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "expense_id", "account_id" },
                principalSchema: "islek",
                principalTable: "business_expenses",
                principalColumns: new[] { "tenant_id", "id", "account_id" },
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "business_expenses", "expense_outbox" })
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE islek.{table} ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE islek.{table} FORCE ROW LEVEL SECURITY;
                    CREATE POLICY tenant_isolation ON islek.{table}
                        USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                        WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_account_movements_business_expenses_tenant_id_expense_id_ac~",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropTable(
                name: "expense_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "business_expenses",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_expense_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_expense_id_account_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropColumn(
                name: "expense_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "(((source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)) AND transfer_out_id IS NULL AND transfer_in_id IS NULL) OR (source = 'TransferOut' AND transfer_out_id IS NOT NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'TransferIn' AND transfer_in_id IS NOT NULL AND transfer_out_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0)");
        }
    }
}
