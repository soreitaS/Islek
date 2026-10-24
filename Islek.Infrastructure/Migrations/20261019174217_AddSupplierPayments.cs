using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSupplierPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AddColumn<Guid>(
                name: "supplier_payment_id",
                schema: "islek",
                table: "party_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "supplier_payments",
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
                    amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    method = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_payments", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_supplier_payments_tenant_id_id_supplier_id", x => new { x.tenant_id, x.id, x.supplier_id });
                    table.CheckConstraint("ck_supplier_payment_amount", "amount > 0");
                    table.CheckConstraint("ck_supplier_payment_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.CheckConstraint("ck_supplier_payment_method", "method IN ('Cash', 'Card', 'Bank')");
                    table.ForeignKey(
                        name: "FK_supplier_payments_goods_receipts_tenant_id_receipt_id_suppl~",
                        columns: x => new { x.tenant_id, x.receipt_id, x.supplier_id },
                        principalSchema: "islek",
                        principalTable: "goods_receipts",
                        principalColumns: new[] { "tenant_id", "id", "supplier_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_supplier_payments_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_supplier_payments_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_payment_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_payment_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_supplier_payment_outbox_supplier_payments_tenant_id_supplie~",
                        columns: x => new { x.tenant_id, x.supplier_payment_id },
                        principalSchema: "islek",
                        principalTable: "supplier_payments",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_supplier_payment_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_supplier_payment_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "supplier_payment_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_party_movements_tenant_id_supplier_payment_id_party_id",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "supplier_payment_id", "party_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount >= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND supplier_payment_id IS NULL AND amount > 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NOT NULL AND amount > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payment_outbox_tenant_id_supplier_payment_id",
                schema: "islek",
                table: "supplier_payment_outbox",
                columns: new[] { "tenant_id", "supplier_payment_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_tenant_id_created_by_user_id",
                schema: "islek",
                table: "supplier_payments",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_tenant_id_receipt_id",
                schema: "islek",
                table: "supplier_payments",
                columns: new[] { "tenant_id", "receipt_id" });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_tenant_id_receipt_id_supplier_id",
                schema: "islek",
                table: "supplier_payments",
                columns: new[] { "tenant_id", "receipt_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_tenant_id_year_sequence",
                schema: "islek",
                table: "supplier_payments",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_party_movements_supplier_payments_tenant_id_supplier_paymen~",
                schema: "islek",
                table: "party_movements",
                columns: new[] { "tenant_id", "supplier_payment_id", "party_id" },
                principalSchema: "islek",
                principalTable: "supplier_payments",
                principalColumns: new[] { "tenant_id", "id", "supplier_id" },
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "supplier_payments", "supplier_payment_outbox" })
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
                name: "FK_party_movements_supplier_payments_tenant_id_supplier_paymen~",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropTable(
                name: "supplier_payment_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "supplier_payments",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_supplier_payment_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropIndex(
                name: "IX_party_movements_tenant_id_supplier_payment_id_party_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.DropColumn(
                name: "supplier_payment_id",
                schema: "islek",
                table: "party_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_party_source_amount",
                schema: "islek",
                table: "party_movements",
                sql: "(receipt_id IS NOT NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NOT NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NULL AND amount >= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NOT NULL AND return_id IS NULL AND refund_id IS NULL AND amount < 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NOT NULL AND refund_id IS NULL AND amount <= 0) OR (receipt_id IS NULL AND sale_id IS NULL AND payment_id IS NULL AND return_id IS NULL AND refund_id IS NOT NULL AND amount > 0)");
        }
    }
}
