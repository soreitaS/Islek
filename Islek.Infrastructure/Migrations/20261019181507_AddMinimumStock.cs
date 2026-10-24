using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMinimumStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "minimum_stock_quantity",
                schema: "islek",
                table: "products",
                type: "numeric(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_products_minimum_stock",
                schema: "islek",
                table: "products",
                sql: "minimum_stock_quantity IS NULL OR (kind = 'Stock' AND minimum_stock_quantity BETWEEN 0 AND 1000000)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_products_minimum_stock",
                schema: "islek",
                table: "products");

            migrationBuilder.DropColumn(
                name: "minimum_stock_quantity",
                schema: "islek",
                table: "products");
        }
    }
}
