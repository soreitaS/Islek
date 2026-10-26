using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerCollections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.AddColumn<Guid>(
                name: "collection_id",
                schema: "islek",
                table: "sale_payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "collection_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "collection_id",
                schema: "islek",
                table: "account_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "customer_collections",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_collections", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_customer_collections_tenant_id_id_account_id", x => new { x.tenant_id, x.id, x.account_id });
                    table.UniqueConstraint("AK_customer_collections_tenant_id_id_customer_id", x => new { x.tenant_id, x.id, x.customer_id });
                    table.CheckConstraint("ck_collection_amount", "amount > 0 AND amount <= 1000000000 AND method IN ('Cash','Card','Bank')");
                    table.CheckConstraint("ck_collection_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.ForeignKey(
                        name: "FK_customer_collections_financial_accounts_tenant_id_account_id",
                        columns: x => new { x.tenant_id, x.account_id },
                        principalSchema: "islek",
                        principalTable: "financial_accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_collections_memberships_tenant_id_created_by_user_~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_collections_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_customer_collections_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "collection_allocations",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    collection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: true),
                    opening_balance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sale_payment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    document_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_collection_allocations", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_collection_allocation", "amount > 0 AND ((sale_id IS NOT NULL AND sale_payment_id IS NOT NULL AND opening_balance_id IS NULL) OR (sale_id IS NULL AND sale_payment_id IS NULL AND opening_balance_id IS NOT NULL))");
                    table.ForeignKey(
                        name: "FK_collection_allocations_customer_collections_tenant_id_colle~",
                        columns: x => new { x.tenant_id, x.collection_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "customer_collections",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_collection_allocations_party_opening_balances_tenant_id_ope~",
                        columns: x => new { x.tenant_id, x.opening_balance_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "party_opening_balances",
                        principalColumns: new[] { "tenant_id", "id", "party_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_collection_allocations_sale_payments_tenant_id_sale_payment~",
                        columns: x => new { x.tenant_id, x.sale_payment_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "sale_payments",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_collection_allocations_sales_tenant_id_sale_id_customer_id",
                        columns: x => new { x.tenant_id, x.sale_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "sales",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_collection_allocations_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "collection_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    collection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_collection_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_collection_outbox_customer_collections_tenant_id_collection~",
                        columns: x => new { x.tenant_id, x.collection_id },
                        principalSchema: "islek",
                        principalTable: "customer_collections",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_collection_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sale_payments_tenant_id_collection_id_customer_id",
                schema: "islek",
                table: "sale_payments",
                columns: new[] { "tenant_id", "collection_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_collection_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "collection_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_collection_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "collection_id", "party_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(collection_id IS NULL AND ((opening_balance_id IS NULL AND (((purchase_return_id IS NULL AND receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0) OR (purchase_return_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0)) AND supplier_refund_id IS NULL OR (supplier_refund_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND amount < 0))) OR (opening_balance_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND supplier_refund_id IS NULL AND amount <> 0))) OR (collection_id IS NOT NULL AND opening_balance_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND supplier_refund_id IS NULL AND amount < 0)");

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_collection_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "collection_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_collection_id_account_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "collection_id", "account_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "(collection_id IS NULL AND (((((((source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)) AND transfer_out_id IS NULL AND transfer_in_id IS NULL) OR (source = 'TransferOut' AND transfer_out_id IS NOT NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'TransferIn' AND transfer_in_id IS NOT NULL AND transfer_out_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0)) AND expense_id IS NULL) OR (source = 'BusinessExpense' AND expense_id IS NOT NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0)) AND supplier_refund_id IS NULL OR (source = 'SupplierRefund' AND supplier_refund_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND expense_id IS NULL AND amount > 0))) OR (source = 'CustomerCollection' AND collection_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND supplier_refund_id IS NULL AND expense_id IS NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND amount > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_collection_allocations_tenant_id_collection_id_customer_id",
                schema: "islek",
                table: "collection_allocations",
                columns: new[] { "tenant_id", "collection_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_collection_allocations_tenant_id_collection_id_opening_bala~",
                schema: "islek",
                table: "collection_allocations",
                columns: new[] { "tenant_id", "collection_id", "opening_balance_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_collection_allocations_tenant_id_collection_id_sale_id",
                schema: "islek",
                table: "collection_allocations",
                columns: new[] { "tenant_id", "collection_id", "sale_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_collection_allocations_tenant_id_opening_balance_id_custome~",
                schema: "islek",
                table: "collection_allocations",
                columns: new[] { "tenant_id", "opening_balance_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_collection_allocations_tenant_id_sale_id_customer_id",
                schema: "islek",
                table: "collection_allocations",
                columns: new[] { "tenant_id", "sale_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_collection_allocations_tenant_id_sale_payment_id_customer_id",
                schema: "islek",
                table: "collection_allocations",
                columns: new[] { "tenant_id", "sale_payment_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_collection_outbox_tenant_id_collection_id",
                schema: "islek",
                table: "collection_outbox",
                columns: new[] { "tenant_id", "collection_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_collections_tenant_id_account_id",
                schema: "islek",
                table: "customer_collections",
                columns: new[] { "tenant_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_collections_tenant_id_created_by_user_id",
                schema: "islek",
                table: "customer_collections",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_collections_tenant_id_customer_id",
                schema: "islek",
                table: "customer_collections",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_customer_collections_tenant_id_year_sequence",
                schema: "islek",
                table: "customer_collections",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_account_movements_customer_collections_tenant_id_collection~",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "collection_id", "account_id" },
                principalSchema: "islek",
                principalTable: "customer_collections",
                principalColumns: new[] { "tenant_id", "id", "account_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_party_movements_customer_collections_tenant_id_collection_i~",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "collection_id", "party_id" },
                principalSchema: "islek",
                principalTable: "customer_collections",
                principalColumns: new[] { "tenant_id", "id", "customer_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sale_payments_customer_collections_tenant_id_collection_id_~",
                schema: "islek",
                table: "sale_payments",
                columns: new[] { "tenant_id", "collection_id", "customer_id" },
                principalSchema: "islek",
                principalTable: "customer_collections",
                principalColumns: new[] { "tenant_id", "id", "customer_id" },
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                ALTER TABLE islek.customer_collections ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.customer_collections FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.customer_collections
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                ALTER TABLE islek.collection_allocations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.collection_allocations FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.collection_allocations
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                ALTER TABLE islek.collection_outbox ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.collection_outbox FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.collection_outbox
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_account_movements_customer_collections_tenant_id_collection~",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_party_movements_customer_collections_tenant_id_collection_i~",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_sale_payments_customer_collections_tenant_id_collection_id_~",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropTable(
                name: "collection_allocations",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "collection_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "customer_collections",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_sale_payments_tenant_id_collection_id_customer_id",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_collection_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_collection_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_collection_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_collection_id_account_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropColumn(
                name: "collection_id",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropColumn(
                name: "collection_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropColumn(
                name: "collection_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(opening_balance_id IS NULL AND (((purchase_return_id IS NULL AND receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0) OR (purchase_return_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0)) AND supplier_refund_id IS NULL OR (supplier_refund_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND amount < 0))) OR (opening_balance_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND purchase_return_id IS NULL AND supplier_refund_id IS NULL AND amount <> 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "((((((source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)) AND transfer_out_id IS NULL AND transfer_in_id IS NULL) OR (source = 'TransferOut' AND transfer_out_id IS NOT NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'TransferIn' AND transfer_in_id IS NOT NULL AND transfer_out_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0)) AND expense_id IS NULL) OR (source = 'BusinessExpense' AND expense_id IS NOT NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0)) AND supplier_refund_id IS NULL OR (source = 'SupplierRefund' AND supplier_refund_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND transfer_out_id IS NULL AND transfer_in_id IS NULL AND expense_id IS NULL AND amount > 0)");
        }
    }
}
