using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LinkPaymentsToAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_account_id_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_amount",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.AddColumn<string>(
                name: "account_code",
                schema: "islek",
                table: "supplier_payments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "account_id",
                schema: "islek",
                table: "supplier_payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "account_name",
                schema: "islek",
                table: "supplier_payments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "account_code",
                schema: "islek",
                table: "sale_refunds",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "account_id",
                schema: "islek",
                table: "sale_refunds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "account_name",
                schema: "islek",
                table: "sale_refunds",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "account_code",
                schema: "islek",
                table: "sale_payments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "account_id",
                schema: "islek",
                table: "sale_payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "account_name",
                schema: "islek",
                table: "sale_payments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "payment_id",
                schema: "islek",
                table: "account_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "refund_id",
                schema: "islek",
                table: "account_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "supplier_payment_id",
                schema: "islek",
                table: "account_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_tenant_id_account_id",
                schema: "islek",
                table: "supplier_payments",
                columns: new[] { "tenant_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_refunds_tenant_id_account_id",
                schema: "islek",
                table: "sale_refunds",
                columns: new[] { "tenant_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_payments_tenant_id_account_id",
                schema: "islek",
                table: "sale_payments",
                columns: new[] { "tenant_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_account_id_operation_date",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "account_id", "operation_date" });

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_account_id_source",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "account_id", "source" },
                unique: true,
                filter: "source = 'Opening'");

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_payment_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "payment_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_refund_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "refund_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_supplier_payment_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "supplier_payment_id" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_amount",
                schema: "islek",
                table: "account_movements",
                sql: "source <> 'Opening' OR amount BETWEEN -1000000000 AND 1000000000");

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "(source = 'Opening' AND payment_id IS NULL AND refund_id IS NULL AND supplier_payment_id IS NULL) OR (source = 'SalePayment' AND payment_id IS NOT NULL AND refund_id IS NULL AND supplier_payment_id IS NULL AND amount > 0) OR (source = 'SaleRefund' AND refund_id IS NOT NULL AND payment_id IS NULL AND supplier_payment_id IS NULL AND amount < 0) OR (source = 'SupplierPayment' AND supplier_payment_id IS NOT NULL AND payment_id IS NULL AND refund_id IS NULL AND amount < 0)");

            migrationBuilder.AddForeignKey(
                name: "FK_account_movements_sale_payments_tenant_id_payment_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "payment_id" },
                principalSchema: "islek",
                principalTable: "sale_payments",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_account_movements_sale_refunds_tenant_id_refund_id",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "refund_id" },
                principalSchema: "islek",
                principalTable: "sale_refunds",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_account_movements_supplier_payments_tenant_id_supplier_paym~",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "supplier_payment_id" },
                principalSchema: "islek",
                principalTable: "supplier_payments",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sale_payments_financial_accounts_tenant_id_account_id",
                schema: "islek",
                table: "sale_payments",
                columns: new[] { "tenant_id", "account_id" },
                principalSchema: "islek",
                principalTable: "financial_accounts",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_sale_refunds_financial_accounts_tenant_id_account_id",
                schema: "islek",
                table: "sale_refunds",
                columns: new[] { "tenant_id", "account_id" },
                principalSchema: "islek",
                principalTable: "financial_accounts",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_supplier_payments_financial_accounts_tenant_id_account_id",
                schema: "islek",
                table: "supplier_payments",
                columns: new[] { "tenant_id", "account_id" },
                principalSchema: "islek",
                principalTable: "financial_accounts",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_account_movements_sale_payments_tenant_id_payment_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_account_movements_sale_refunds_tenant_id_refund_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_account_movements_supplier_payments_tenant_id_supplier_paym~",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropForeignKey(
                name: "FK_sale_payments_financial_accounts_tenant_id_account_id",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropForeignKey(
                name: "FK_sale_refunds_financial_accounts_tenant_id_account_id",
                schema: "islek",
                table: "sale_refunds");

            migrationBuilder.DropForeignKey(
                name: "FK_supplier_payments_financial_accounts_tenant_id_account_id",
                schema: "islek",
                table: "supplier_payments");

            migrationBuilder.DropIndex(
                name: "IX_supplier_payments_tenant_id_account_id",
                schema: "islek",
                table: "supplier_payments");

            migrationBuilder.DropIndex(
                name: "IX_sale_refunds_tenant_id_account_id",
                schema: "islek",
                table: "sale_refunds");

            migrationBuilder.DropIndex(
                name: "IX_sale_payments_tenant_id_account_id",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_account_id_operation_date",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_account_id_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_payment_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_refund_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropIndex(
                name: "IX_account_movements_tenant_id_supplier_payment_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_amount",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropColumn(
                name: "account_code",
                schema: "islek",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "account_id",
                schema: "islek",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "account_name",
                schema: "islek",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "account_code",
                schema: "islek",
                table: "sale_refunds");

            migrationBuilder.DropColumn(
                name: "account_id",
                schema: "islek",
                table: "sale_refunds");

            migrationBuilder.DropColumn(
                name: "account_name",
                schema: "islek",
                table: "sale_refunds");

            migrationBuilder.DropColumn(
                name: "account_code",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropColumn(
                name: "account_id",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropColumn(
                name: "account_name",
                schema: "islek",
                table: "sale_payments");

            migrationBuilder.DropColumn(
                name: "payment_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropColumn(
                name: "refund_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.DropColumn(
                name: "supplier_payment_id",
                schema: "islek",
                table: "account_movements");

            migrationBuilder.CreateIndex(
                name: "IX_account_movements_tenant_id_account_id_source",
                schema: "islek",
                table: "account_movements",
                columns: new[] { "tenant_id", "account_id", "source" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_amount",
                schema: "islek",
                table: "account_movements",
                sql: "amount BETWEEN -1000000000 AND 1000000000");

            migrationBuilder.AddCheckConstraint(
                name: "ck_account_movement_source",
                schema: "islek",
                table: "account_movements",
                sql: "source = 'Opening'");
        }
    }
}
