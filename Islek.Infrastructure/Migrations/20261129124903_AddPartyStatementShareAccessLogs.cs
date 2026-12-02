using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyStatementShareAccessLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "party_statement_share_access_logs",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    share_link_id = table.Column<Guid>(type: "uuid", nullable: false),
                    accessed_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    client_ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_party_statement_share_access_logs", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_party_statement_share_access_outcome", "outcome IN ('Granted', 'Expired', 'Revoked', 'Rejected')");
                    table.ForeignKey(
                        name: "FK_party_statement_share_access_logs_party_statement_share_lin~",
                        columns: x => new { x.tenant_id, x.share_link_id },
                        principalSchema: "islek",
                        principalTable: "party_statement_share_links",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_party_statement_share_access_logs_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_party_statement_share_access_logs_tenant_id_share_link_id_a~",
                schema: "islek",
                table: "party_statement_share_access_logs",
                columns: new[] { "tenant_id", "share_link_id", "accessed_at_utc" });

            migrationBuilder.Sql("""
                ALTER TABLE islek.party_statement_share_access_logs ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.party_statement_share_access_logs FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.party_statement_share_access_logs
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "party_statement_share_access_logs",
                schema: "islek");
        }
    }
}
