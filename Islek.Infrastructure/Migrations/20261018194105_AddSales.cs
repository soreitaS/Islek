using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_receipt_values",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_purchase_payable",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AlterColumn<Guid>(
                name: "receipt_line_id",
                schema: "islek",
                table: "stock_movements",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "sale_line_id",
                schema: "islek",
                table: "stock_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "receipt_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "sale_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sales",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    customer_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    net_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sales", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_sales_tenant_id_id_customer_id", x => new { x.tenant_id, x.id, x.customer_id });
                    table.CheckConstraint("ck_sale_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.CheckConstraint("ck_sale_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount");
                    table.ForeignKey(
                        name: "FK_sales_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_parties_tenant_id_customer_id",
                        columns: x => new { x.tenant_id, x.customer_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sales_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sale_lines",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tax_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    price_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    net_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false),
                    net_cost = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sale_lines", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_sale_lines_tenant_id_id_product_id", x => new { x.tenant_id, x.id, x.product_id });
                    table.CheckConstraint("ck_sale_line_kind", "kind = 'Stock' OR (kind = 'Service' AND unit_cost = 0 AND net_cost = 0)");
                    table.CheckConstraint("ck_sale_line_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')");
                    table.CheckConstraint("ck_sale_line_totals", "net_amount >= 0 AND tax_amount >= 0 AND total_amount = net_amount + tax_amount AND unit_cost >= 0 AND net_cost >= 0");
                    table.CheckConstraint("ck_sale_line_values", "quantity > 0 AND quantity <= 1000000 AND unit_price BETWEEN 0 AND 1000000000 AND tax_rate BETWEEN 0 AND 100 AND position > 0");
                    table.ForeignKey(
                        name: "FK_sale_lines_products_tenant_id_product_id",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalSchema: "islek",
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_lines_sales_tenant_id_sale_id",
                        columns: x => new { x.tenant_id, x.sale_id },
                        principalSchema: "islek",
                        principalTable: "sales",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_lines_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "sale_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sale_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_sale_outbox_sales_tenant_id_sale_id",
                        columns: x => new { x.tenant_id, x.sale_id },
                        principalSchema: "islek",
                        principalTable: "sales",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_sale_line_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "sale_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_sale_line_id_product_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "sale_line_id", "product_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements",
                sql: "(receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND quantity < 0 AND net_cost <= 0)");

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_sale_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "sale_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_sale_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "sale_id", "party_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(receipt_id IS NOT NULL AND sale_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NOT NULL AND amount >= 0)");

            migrationBuilder.CreateIndex(
                name: "IX_sale_lines_tenant_id_product_id",
                schema: "islek",
                table: "sale_lines",
                columns: new[] { "tenant_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_lines_tenant_id_sale_id_position",
                schema: "islek",
                table: "sale_lines",
                columns: new[] { "tenant_id", "sale_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sale_outbox_tenant_id_sale_id",
                schema: "islek",
                table: "sale_outbox",
                columns: new[] { "tenant_id", "sale_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sales_tenant_id_created_by_user_id",
                schema: "islek",
                table: "sales",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_tenant_id_customer_id",
                schema: "islek",
                table: "sales",
                columns: new[] { "tenant_id", "customer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sales_tenant_id_year_sequence",
                schema: "islek",
                table: "sales",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_party_movements_sales_tenant_id_sale_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "sale_id", "party_id" },
                principalSchema: "islek",
                principalTable: "sales",
                principalColumns: new[] { "tenant_id", "id", "customer_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_stock_movements_sale_lines_tenant_id_sale_line_id_product_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "sale_line_id", "product_id" },
                principalSchema: "islek",
                principalTable: "sale_lines",
                principalColumns: new[] { "tenant_id", "id", "product_id" },
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "sales", "sale_lines", "sale_outbox" })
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
                name: "FK_party_movements_sales_tenant_id_sale_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_stock_movements_sale_lines_tenant_id_sale_line_id_product_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropTable(
                name: "sale_lines",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "sale_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "sales",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_sale_line_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_sale_line_id_product_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_sale_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_sale_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropColumn(
                name: "sale_line_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "sale_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AlterColumn<Guid>(
                name: "receipt_line_id",
                schema: "islek",
                table: "stock_movements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "receipt_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_receipt_values",
                schema: "islek",
                table: "stock_movements",
                sql: "quantity > 0 AND net_cost >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_purchase_payable",
                schema: "islek",
                table: "party_movements",
                sql: "amount <= 0");
        }
    }
}
