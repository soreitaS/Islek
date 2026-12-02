using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPartyStatementShareLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "party_statement_share_links",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_from = table.Column<DateOnly>(type: "date", nullable: false),
                    period_to = table.Column<DateOnly>(type: "date", nullable: false),
                    valid_for_days = table.Column<int>(type: "integer", nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_party_statement_share_links", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_party_statement_share_scope", "period_from <= period_to AND valid_for_days IN (1, 7, 30) AND token_hash ~ '^[0-9A-F]{64}$'");
                    table.ForeignKey(
                        name: "FK_party_statement_share_links_memberships_tenant_id_created_b~",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_party_statement_share_links_parties_tenant_id_party_id",
                        columns: x => new { x.tenant_id, x.party_id },
                        principalSchema: "islek",
                        principalTable: "parties",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_party_statement_share_links_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_party_statement_share_links_tenant_id_created_by_user_id",
                schema: "islek",
                table: "party_statement_share_links",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_party_statement_share_links_tenant_id_party_id_created_at_u~",
                schema: "islek",
                table: "party_statement_share_links",
                columns: new[] { "tenant_id", "party_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_party_statement_share_links_tenant_id_token_hash",
                schema: "islek",
                table: "party_statement_share_links",
                columns: new[] { "tenant_id", "token_hash" },
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE islek.party_statement_share_links ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.party_statement_share_links FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.party_statement_share_links
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "party_statement_share_links",
                schema: "islek");
        }
    }
}
