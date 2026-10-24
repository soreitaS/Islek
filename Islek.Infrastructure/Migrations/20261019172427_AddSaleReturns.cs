using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleReturns : Migration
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
                name: "return_line_id",
                schema: "islek",
                table: "stock_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "return_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_sale_lines_tenant_id_id_sale_id_product_id",
                schema: "islek",
                table: "sale_lines",
                columns: new[] { "tenant_id", "id", "sale_id", "product_id" });

            migrationBuilder.CreateTable(
                name: "sale_returns",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    customer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sale_returns", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_sale_returns_tenant_id_id_customer_id", x => new { x.tenant_id, x.id, x.customer_id });
                    table.UniqueConstraint("AK_sale_returns_tenant_id_id_sale_id", x => new { x.tenant_id, x.id, x.sale_id });
                    table.CheckConstraint("ck_return_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.CheckConstraint("ck_return_reason", "btrim(reason) <> ''");
                    table.CheckConstraint("ck_return_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount");
                    table.ForeignKey(
                        name: "FK_sale_returns_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_returns_sales_tenant_id_sale_id_customer_id",
                        columns: x => new { x.tenant_id, x.sale_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "sales",
                        principalColumns: new[] { "tenant_id", "id", "customer_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_returns_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "return_outbox",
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
                    table.PrimaryKey("PK_return_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_return_outbox_sale_returns_tenant_id_return_id",
                        columns: x => new { x.tenant_id, x.return_id },
                        principalSchema: "islek",
                        principalTable: "sale_returns",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_return_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sale_return_lines",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tax_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    price_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false),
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
                    table.PrimaryKey("PK_sale_return_lines", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_sale_return_lines_tenant_id_id_product_id", x => new { x.tenant_id, x.id, x.product_id });
                    table.CheckConstraint("ck_return_line_kind", "kind = 'Stock' OR (kind = 'Service' AND unit_cost = 0 AND net_cost = 0)");
                    table.CheckConstraint("ck_return_line_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')");
                    table.CheckConstraint("ck_return_line_values", "quantity > 0 AND quantity <= 1000000 AND net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount AND unit_cost >= 0 AND net_cost >= 0");
                    table.ForeignKey(
                        name: "FK_sale_return_lines_sale_lines_tenant_id_sale_line_id_sale_id~",
                        columns: x => new { x.tenant_id, x.sale_line_id, x.sale_id, x.product_id },
                        principalSchema: "islek",
                        principalTable: "sale_lines",
                        principalColumns: new[] { "tenant_id", "id", "sale_id", "product_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_return_lines_sale_returns_tenant_id_return_id_sale_id",
                        columns: x => new { x.tenant_id, x.return_id, x.sale_id },
                        principalSchema: "islek",
                        principalTable: "sale_returns",
                        principalColumns: new[] { "tenant_id", "id", "sale_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_return_lines_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_return_line_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "return_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_return_line_id_product_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "return_line_id", "product_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements",
                sql: "(receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND return_line_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NOT NULL AND quantity > 0 AND net_cost >= 0)");

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_return_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "return_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_return_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "return_id", "party_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND amount >= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND amount < 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND amount <= 0)");

            migrationBuilder.CreateIndex(
                name: "IX_return_outbox_tenant_id_return_id",
                schema: "islek",
                table: "return_outbox",
                columns: new[] { "tenant_id", "return_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sale_return_lines_tenant_id_return_id_sale_id",
                schema: "islek",
                table: "sale_return_lines",
                columns: new[] { "tenant_id", "return_id", "sale_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_return_lines_tenant_id_return_id_sale_line_id",
                schema: "islek",
                table: "sale_return_lines",
                columns: new[] { "tenant_id", "return_id", "sale_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sale_return_lines_tenant_id_sale_line_id_sale_id_product_id",
                schema: "islek",
                table: "sale_return_lines",
                columns: new[] { "tenant_id", "sale_line_id", "sale_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_returns_tenant_id_created_by_user_id",
                schema: "islek",
                table: "sale_returns",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_returns_tenant_id_sale_id_customer_id",
                schema: "islek",
                table: "sale_returns",
                columns: new[] { "tenant_id", "sale_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_returns_tenant_id_year_sequence",
                schema: "islek",
                table: "sale_returns",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_party_movements_sale_returns_tenant_id_return_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "return_id", "party_id" },
                principalSchema: "islek",
                principalTable: "sale_returns",
                principalColumns: new[] { "tenant_id", "id", "customer_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_stock_movements_sale_return_lines_tenant_id_return_line_id_~",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "return_line_id", "product_id" },
                principalSchema: "islek",
                principalTable: "sale_return_lines",
                principalColumns: new[] { "tenant_id", "id", "product_id" },
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "sale_returns", "sale_return_lines", "return_outbox" })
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
                name: "FK_party_movements_sale_returns_tenant_id_return_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_stock_movements_sale_return_lines_tenant_id_return_line_id_~",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropTable(
                name: "return_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "sale_return_lines",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "sale_returns",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_return_line_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_return_line_id_product_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_sale_lines_tenant_id_id_sale_id_product_id",
                schema: "islek",
                table: "sale_lines");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_return_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_return_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropColumn(
                name: "return_line_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "return_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements",
                sql: "(receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND quantity < 0 AND net_cost <= 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND amount >= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND amount < 0)");
        }
    }
}
