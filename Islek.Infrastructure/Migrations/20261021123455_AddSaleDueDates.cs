using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleDueDates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "due_date",
                schema: "islek",
                table: "sales",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_sales_tenant_id_due_date_id",
                schema: "islek",
                table: "sales",
                columns: new[] { "tenant_id", "due_date", "id" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_sale_due_date",
                schema: "islek",
                table: "sales",
                sql: "due_date IS NULL OR (due_date >= operation_date AND due_date <= DATE '2100-12-31')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_sales_tenant_id_due_date_id",
                schema: "islek",
                table: "sales");

            migrationBuilder.DropCheckConstraint(
                name: "ck_sale_due_date",
                schema: "islek",
                table: "sales");

            migrationBuilder.DropColumn(
                name: "due_date",
                schema: "islek",
                table: "sales");
        }
    }
}
