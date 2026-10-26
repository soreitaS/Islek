using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleLineDiscounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "discount_amount",
                schema: "islek",
                table: "sale_return_lines",
                type: "numeric(24,2)",
                precision: 24,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "discount_kind",
                schema: "islek",
                table: "sale_return_lines",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<decimal>(
                name: "discount_net_amount",
                schema: "islek",
                table: "sale_return_lines",
                type: "numeric(24,2)",
                precision: 24,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "discount_reason",
                schema: "islek",
                table: "sale_return_lines",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_value",
                schema: "islek",
                table: "sale_return_lines",
                type: "numeric(24,2)",
                precision: 24,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_amount",
                schema: "islek",
                table: "sale_lines",
                type: "numeric(24,2)",
                precision: 24,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "discount_kind",
                schema: "islek",
                table: "sale_lines",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<decimal>(
                name: "discount_net_amount",
                schema: "islek",
                table: "sale_lines",
                type: "numeric(24,2)",
                precision: 24,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "discount_reason",
                schema: "islek",
                table: "sale_lines",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_value",
                schema: "islek",
                table: "sale_lines",
                type: "numeric(24,2)",
                precision: 24,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "ck_sale_return_lines_discount",
                schema: "islek",
                table: "sale_return_lines",
                sql: "discount_amount >= 0 AND discount_net_amount >= 0 AND ((discount_kind = 'None' AND discount_value = 0 AND discount_amount = 0 AND discount_net_amount = 0 AND discount_reason IS NULL) OR (discount_kind IN ('Amount','Percentage') AND discount_value > 0 AND (discount_kind <> 'Percentage' OR discount_value <= 100) AND discount_reason IS NOT NULL AND btrim(discount_reason) <> ''))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_sale_lines_discount",
                schema: "islek",
                table: "sale_lines",
                sql: "discount_amount >= 0 AND discount_net_amount >= 0 AND ((discount_kind = 'None' AND discount_value = 0 AND discount_amount = 0 AND discount_net_amount = 0 AND discount_reason IS NULL) OR (discount_kind IN ('Amount','Percentage') AND discount_value > 0 AND (discount_kind <> 'Percentage' OR discount_value <= 100) AND discount_reason IS NOT NULL AND btrim(discount_reason) <> ''))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_sale_return_lines_discount",
                schema: "islek",
                table: "sale_return_lines");

            migrationBuilder.DropCheckConstraint(
                name: "ck_sale_lines_discount",
                schema: "islek",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "discount_amount",
                schema: "islek",
                table: "sale_return_lines");

            migrationBuilder.DropColumn(
                name: "discount_kind",
                schema: "islek",
                table: "sale_return_lines");

            migrationBuilder.DropColumn(
                name: "discount_net_amount",
                schema: "islek",
                table: "sale_return_lines");

            migrationBuilder.DropColumn(
                name: "discount_reason",
                schema: "islek",
                table: "sale_return_lines");

            migrationBuilder.DropColumn(
                name: "discount_value",
                schema: "islek",
                table: "sale_return_lines");

            migrationBuilder.DropColumn(
                name: "discount_amount",
                schema: "islek",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "discount_kind",
                schema: "islek",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "discount_net_amount",
                schema: "islek",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "discount_reason",
                schema: "islek",
                table: "sale_lines");

            migrationBuilder.DropColumn(
                name: "discount_value",
                schema: "islek",
                table: "sale_lines");
        }
    }
}
