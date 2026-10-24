using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.AddColumn<Guid>(
                name: "transfer_in_id",
                schema: "islek",
                table: "account_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "transfer_out_id",
                schema: "islek",
                table: "account_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "account_transfers",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    target_account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    target_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    currency_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_account_transfers", x => new { x.tenant_id, x.id });
                    table.UniqueConstraint("AK_account_transfers_tenant_id_id_source_account_id", x => new { x.tenant_id, x.id, x.source_account_id });
                    table.UniqueConstraint("AK_account_transfers_tenant_id_id_target_account_id", x => new { x.tenant_id, x.id, x.target_account_id });
                    table.CheckConstraint("ck_transfer_accounts", "source_account_id <> target_account_id");
                    table.CheckConstraint("ck_transfer_amount", "amount > 0 AND amount <= 1000000000 AND currency_code = 'TRY'");
                    table.CheckConstraint("ck_transfer_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31' AND year = EXTRACT(YEAR FROM operation_date) AND sequence > 0");
                    table.ForeignKey(
                        name: "FK_account_transfers_financial_accounts_tenant_id_source_accou~",
                        columns: x => new { x.tenant_id, x.source_account_id },
                        principalSchema: "islek",
                        principalTable: "financial_accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_account_transfers_financial_accounts_tenant_id_target_accou~",
                        columns: x => new { x.tenant_id, x.target_account_id },
                        principalSchema: "islek",
                        principalTable: "financial_accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_account_transfers_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_account_transfers_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "transfer_outbox",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_transfer_outbox", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_transfer_outbox_account_transfers_tenant_id_transfer_id",
                        columns: x => new { x.tenant_id, x.transfer_id },
                        principalSchema: "islek",
                        principalTable: "account_transfers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_transfer_outbox_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_transfer_in_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "transfer_in_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_transfer_in_id_account_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "transfer_in_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_transfer_out_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "transfer_out_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_transfer_out_id_account_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "transfer_out_id", "account_id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "(((source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)) AND transfer_out_id IS NULL AND transfer_in_id IS NULL) OR (source = 'TransferOut' AND transfer_out_id IS NOT NULL AND transfer_in_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'TransferIn' AND transfer_in_id IS NOT NULL AND transfer_out_id IS NULL AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0)");

            migrationBuilder.CreateIndex(
                name: "IX_account_transfers_tenant_id_created_by_user_id",
                schema: "islek",
                table: "account_transfers",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_account_transfers_tenant_id_source_account_id",
                schema: "islek",
                table: "account_transfers",
                columns: new[] { "tenant_id", "source_account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_account_transfers_tenant_id_target_account_id",
                schema: "islek",
                table: "account_transfers",
                columns: new[] { "tenant_id", "target_account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_account_transfers_tenant_id_year_sequence",
                schema: "islek",
                table: "account_transfers",
                columns: new[] { "tenant_id", "year", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_transfer_outbox_tenant_id_transfer_id",
                schema: "islek",
                table: "transfer_outbox",
                columns: new[] { "tenant_id", "transfer_id" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_account_movements_account_transfers_tenant_id_transfer_in_i~",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "transfer_in_id", "account_id" },
                principalSchema: "islek",
                principalTable: "account_transfers",
                principalColumns: new[] { "tenant_id", "id", "target_account_id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_account_movements_account_transfers_tenant_id_transfer_out_~",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "transfer_out_id", "account_id" },
                principalSchema: "islek",
                principalTable: "account_transfers",
                principalColumns: new[] { "tenant_id", "id", "source_account_id" },
                onDelete: ReferentialAction.Restrict);
            foreach (var table in new[] { "account_transfers", "transfer_outbox" })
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
                name: "FK_account_movements_account_transfers_tenant_id_transfer_in_i~",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_account_movements_account_transfers_tenant_id_transfer_out_~",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropTable(
                name: "transfer_outbox",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "account_transfers",
                schema: "islek");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_transfer_in_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_transfer_in_id_account_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_transfer_out_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_transfer_out_id_account_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropColumn(
                name: "transfer_in_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropColumn(
                name: "transfer_out_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "(source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)");
        }
    }
}
