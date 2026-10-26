using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGeneralCustomerCheckout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "paid_at_checkout",
                schema: "islek",
                table: "sales",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "is_general_customer",
                schema: "islek",
                table: "parties",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_sale_checkout",
                schema: "islek",
                table: "sales",
                sql: "NOT paid_at_checkout OR due_date IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_parties_tenant_id",
                schema: "islek",
                table: "parties",
                column: "tenant_id",
                unique: true,
                filter: "is_general_customer");

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_general",
                schema: "islek",
                table: "parties",
                sql: "NOT is_general_customer OR (is_customer AND NOT is_supplier AND is_active AND phone IS NULL AND email IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sale_checkout",
                schema: "islek",
                table: "sales");

            migrationBuilder.DropIndex(
                name: "IX_parties_tenant_id",
                schema: "islek",
                table: "parties");

            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_general",
                schema: "islek",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "paid_at_checkout",
                schema: "islek",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "is_general_customer",
                schema: "islek",
                table: "parties");
        }
    }
}
