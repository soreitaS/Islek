using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchaseReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AddColumn<Guid>(
                name: "purchase_return_line_id",
                schema: "islek",
                table: "stock_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "purchase_return_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_goods_receipt_lines_tenant_id_id_receipt_id_product_id",
                schema: "islek",
                table: "goods_receipt_lines",
                columns: new[] { "tenant_id", "id", "receipt_id", "product_id" });

            migrationBuilder.CreateTable(
                name: "purchase_returns",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    supplier_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    net_cost = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_returns", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_purchase_returns_tenant_id_id_receipt_id", x => new { x.tenant_id, x.id, x.receipt_id });
                    table.UniqueConstraint("AK_purchase_returns_tenant_id_id_supplier_id", x => new { x.tenant_id, x.id, x.supplier_id });
                    table.CheckConstraint("ck_purchase_return_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.CheckConstraint("ck_purchase_return_reason", "btrim(reason) <> ''");
                    table.CheckConstraint("ck_purchase_return_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount AND net_cost >= 0");
                    table.ForeignKey(
                        name: "FK_purchase_returns_goods_receipts_tenant_id_receipt_id_suppli~",
                        columns: x => new { x.tenant_id, x.receipt_id, x.supplier_id },
                        principalSchema: "islek",
                        principalTable: "goods_receipts",
                        principalColumns: new[] { "tenant_id", "id", "supplier_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_returns_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_returns_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_return_lines",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receipt_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tax_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    price_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    net_cost = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_return_lines", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_purchase_return_lines_tenant_id_id_product_id", x => new { x.tenant_id, x.id, x.product_id });
                    table.CheckConstraint("ck_purchase_return_line_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')");
                    table.CheckConstraint("ck_purchase_return_line_values", "quantity > 0 AND quantity <= 1000000 AND net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount AND net_cost >= 0");
                    table.ForeignKey(
                        name: "FK_purchase_return_lines_goods_receipt_lines_tenant_id_receipt~",
                        columns: x => new { x.tenant_id, x.receipt_line_id, x.receipt_id, x.product_id },
                        principalSchema: "islek",
                        principalTable: "goods_receipt_lines",
                        principalColumns: new[] { "tenant_id", "id", "receipt_id", "product_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_return_lines_purchase_returns_tenant_id_return_id_~",
                        columns: x => new { x.tenant_id, x.return_id, x.receipt_id },
                        principalSchema: "islek",
                        principalTable: "purchase_returns",
                        principalColumns: new[] { "tenant_id", "id", "receipt_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_return_lines_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_return_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_return_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_purchase_return_outbox_purchase_returns_tenant_id_return_id",
                        columns: x => new { x.tenant_id, x.return_id },
                        principalSchema: "islek",
                        principalTable: "purchase_returns",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_return_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_purchase_return_line_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "purchase_return_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_purchase_return_line_id_product_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "purchase_return_line_id", "product_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements",
                sql: "(purchase_return_line_id IS NULL AND receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (purchase_return_line_id IS NULL AND receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (purchase_return_line_id IS NULL AND receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NOT NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (purchase_return_line_id IS NULL AND receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NOT NULL AND ((quantity > 0 AND net_cost >= 0) OR (purchase_return_line_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (purchase_return_line_id IS NULL AND quantity = 0 AND net_cost = 0))) OR (purchase_return_line_id IS NOT NULL AND receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity < 0 AND net_cost <= 0)");

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_purchase_return_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "purchase_return_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_purchase_return_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "purchase_return_id", "party_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(purchase_return_id IS NULL AND receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (purchase_return_id IS NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0) OR (purchase_return_id IS NOT NULL AND receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0)");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_lines_tenant_id_receipt_line_id_receipt_id_~",
                schema: "islek",
                table: "purchase_return_lines",
                columns: new[] { "tenant_id", "receipt_line_id", "receipt_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_lines_tenant_id_return_id_receipt_id",
                schema: "islek",
                table: "purchase_return_lines",
                columns: new[] { "tenant_id", "return_id", "receipt_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_lines_tenant_id_return_id_receipt_line_id",
                schema: "islek",
                table: "purchase_return_lines",
                columns: new[] { "tenant_id", "return_id", "receipt_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_outbox_tenant_id_return_id",
                schema: "islek",
                table: "purchase_return_outbox",
                columns: new[] { "tenant_id", "return_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_returns_tenant_id_created_by_user_id",
                schema: "islek",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_returns_tenant_id_receipt_id_supplier_id",
                schema: "islek",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "receipt_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_returns_tenant_id_year_sequence",
                schema: "islek",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_party_movements_purchase_returns_tenant_id_purchase_return_~",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "purchase_return_id", "party_id" },
                principalSchema: "islek",
                principalTable: "purchase_returns",
                principalColumns: new[] { "tenant_id", "id", "supplier_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_stock_movements_purchase_return_lines_tenant_id_purchase_re~",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "purchase_return_line_id", "product_id" },
                principalSchema: "islek",
                principalTable: "purchase_return_lines",
                principalColumns: new[] { "tenant_id", "id", "product_id" },
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "purchase_returns", "purchase_return_lines", "purchase_return_outbox" })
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
                name: "FK_party_movements_purchase_returns_tenant_id_purchase_return_~",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_stock_movements_purchase_return_lines_tenant_id_purchase_re~",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropTable(
                name: "purchase_return_lines",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "purchase_return_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "purchase_returns",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_purchase_return_line_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_purchase_return_line_id_product_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_purchase_return_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_purchase_return_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_goods_receipt_lines_tenant_id_id_receipt_id_product_id",
                schema: "islek",
                table: "goods_receipt_lines");

            migrationBuilder.DropColumn(
                name: "purchase_return_line_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "purchase_return_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements",
                sql: "(receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NOT NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NOT NULL AND ((quantity > 0 AND net_cost >= 0) OR (quantity < 0 AND net_cost <= 0) OR (quantity = 0 AND net_cost = 0)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0)");
        }
    }
}
