using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyContacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "email",
                schema: "islek",
                table: "parties",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "phone",
                schema: "islek",
                table: "parties",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_parties_phone",
                schema: "islek",
                table: "parties",
                sql: "phone IS NULL OR phone ~ '^[+][1-9][0-9]{7,14}$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_parties_phone",
                schema: "islek",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "email",
                schema: "islek",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "phone",
                schema: "islek",
                table: "parties");
        }
    }
}
