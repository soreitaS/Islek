using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStockCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.AddColumn<Guid>(
                name: "count_id",
                schema: "islek",
                table: "stock_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "stock_counts",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    stock_revision = table.Column<long>(type: "bigint", nullable: false),
                    system_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    counted_quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    difference = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(24,8)", precision: 24, scale: 8, nullable: false),
                    net_cost = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_counts", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_stock_counts_tenant_id_id_product_id", x => new { x.tenant_id, x.id, x.product_id });
                    table.CheckConstraint("ck_count_cost", "unit_cost >= 0 AND ((difference > 0 AND net_cost >= 0) OR (difference < 0 AND net_cost <= 0) OR (difference = 0 AND net_cost = 0))");
                    table.CheckConstraint("ck_count_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.CheckConstraint("ck_count_quantity", "system_quantity >= 0 AND counted_quantity BETWEEN 0 AND 1000000 AND difference = counted_quantity - system_quantity AND stock_revision >= 0");
                    table.CheckConstraint("ck_count_reason", "btrim(reason) <> ''");
                    table.ForeignKey(
                        name: "FK_stock_counts_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_counts_products_tenant_id_product_id",
                        columns: x => new { x.tenant_id, x.product_id },
                        principalSchema: "islek",
                        principalTable: "products",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_counts_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_count_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    count_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_count_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_stock_count_outbox_stock_counts_tenant_id_count_id",
                        columns: x => new { x.tenant_id, x.count_id },
                        principalSchema: "islek",
                        principalTable: "stock_counts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_count_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_count_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "count_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_count_id_product_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "count_id", "product_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements",
                sql: "(receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND return_line_id IS NULL AND count_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NOT NULL AND count_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND count_id IS NOT NULL AND ((quantity > 0 AND net_cost >= 0) OR (quantity < 0 AND net_cost <= 0) OR (quantity = 0 AND net_cost = 0)))");

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_outbox_tenant_id_count_id",
                schema: "islek",
                table: "stock_count_outbox",
                columns: new[] { "tenant_id", "count_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_counts_tenant_id_created_by_user_id",
                schema: "islek",
                table: "stock_counts",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_counts_tenant_id_product_id",
                schema: "islek",
                table: "stock_counts",
                columns: new[] { "tenant_id", "product_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_counts_tenant_id_year_sequence",
                schema: "islek",
                table: "stock_counts",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_stock_movements_stock_counts_tenant_id_count_id_product_id",
                schema: "islek",
                table: "stock_movements",
                columns: new[] { "tenant_id", "count_id", "product_id" },
                principalSchema: "islek",
                principalTable: "stock_counts",
                principalColumns: new[] { "tenant_id", "id", "product_id" },
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "stock_counts", "stock_count_outbox" })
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
                name: "FK_stock_movements_stock_counts_tenant_id_count_id_product_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropTable(
                name: "stock_count_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "stock_counts",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_count_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_count_id_product_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "count_id",
                schema: "islek",
                table: "stock_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_stock_source_values",
                schema: "islek",
                table: "stock_movements",
                sql: "(receipt_line_id IS NOT NULL AND sale_line_id IS NULL AND return_line_id IS NULL AND quantity > 0 AND net_cost >= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NOT NULL AND return_line_id IS NULL AND quantity < 0 AND net_cost <= 0) OR (receipt_line_id IS NULL AND sale_line_id IS NULL AND return_line_id IS NOT NULL AND quantity > 0 AND net_cost >= 0)");
        }
    }
}
