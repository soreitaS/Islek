using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPosCommissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "commission_amount",
                schema: "islek",
                table: "account_transfers",
                type: "numeric(24,2)",
                precision: 24,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_account_transfers_tenant_id_id_commission_amount_operation_~",
                schema: "islek",
                table: "account_transfers",
                columns: new[] { "tenant_id", "id", "commission_amount", "operation_date" });

            migrationBuilder.CreateTable(
                name: "pos_commission_expenses",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    operation_date = table.Column<DateOnly>(type: "date", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_pos_commission_expenses", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_pos_commission_amount", "amount > 0 AND amount <= 1000000000");
                    table.CheckConstraint("ck_pos_commission_date", "operation_date BETWEEN DATE '2000-01-01' AND DATE '2100-12-31'");
                    table.ForeignKey(
                        name: "FK_pos_commission_expenses_account_transfers_tenant_id_transfe~",
                        columns: x => new { x.tenant_id, x.transfer_id, x.amount, x.operation_date },
                        principalSchema: "islek",
                        principalTable: "account_transfers",
                        principalColumns: new[] { "tenant_id", "id", "commission_amount", "operation_date" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_pos_commission_expenses_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_transfer_commission",
                schema: "islek",
                table: "account_transfers",
                sql: "commission_amount >= 0 AND commission_amount < amount");

            migrationBuilder.CreateIndex(
                name: "IX_pos_commission_expenses_tenant_id_operation_date_id",
                schema: "islek",
                table: "pos_commission_expenses",
                columns: new[] { "tenant_id", "operation_date", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_pos_commission_expenses_tenant_id_transfer_id",
                schema: "islek",
                table: "pos_commission_expenses",
                columns: new[] { "tenant_id", "transfer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_pos_commission_expenses_tenant_id_transfer_id_amount_operat~",
                schema: "islek",
                table: "pos_commission_expenses",
                columns: new[] { "tenant_id", "transfer_id", "amount", "operation_date" });
            migrationBuilder.Sql("""
                ALTER TABLE islek.pos_commission_expenses ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.pos_commission_expenses FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.pos_commission_expenses
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pos_commission_expenses",
                schema: "islek");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_account_transfers_tenant_id_id_commission_amount_operation_~",
                schema: "islek",
                table: "account_transfers");

            migrationBuilder.DropCheckConstraint(
                name: "ck_transfer_commission",
                schema: "islek",
                table: "account_transfers");

            migrationBuilder.DropColumn(
                name: "commission_amount",
                schema: "islek",
                table: "account_transfers");
        }
    }
}
