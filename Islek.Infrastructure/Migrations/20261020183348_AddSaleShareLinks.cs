using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleShareLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sale_share_links",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sale_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revoked_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    token_ciphertext = table.Column<string>(type: "character varying(4096)", maxLength: 4096, nullable: false),
                    snapshot_json = table.Column<string>(type: "jsonb", nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sale_share_links", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_sale_share_snapshot", "jsonb_typeof(snapshot_json) = 'object' AND octet_length(token_hash) = 64 AND octet_length(request_hash) = 64");
                    table.ForeignKey(
                        name: "FK_sale_share_links_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_share_links_sales_tenant_id_sale_id",
                        columns: x => new { x.tenant_id, x.sale_id },
                        principalSchema: "islek",
                        principalTable: "sales",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_sale_share_links_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sale_share_links_tenant_id_created_by_user_id",
                schema: "islek",
                table: "sale_share_links",
                columns: new[] { "tenant_id", "created_by_user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_share_links_tenant_id_sale_id_created_at_utc",
                schema: "islek",
                table: "sale_share_links",
                columns: new[] { "tenant_id", "sale_id", "created_at_utc" });

            migrationBuilder.CreateIndex(
                name: "IX_sale_share_links_tenant_id_token_hash",
                schema: "islek",
                table: "sale_share_links",
                columns: new[] { "tenant_id", "token_hash" },
                unique: true);
            migrationBuilder.Sql("""
                ALTER TABLE islek.sale_share_links ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.sale_share_links FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.sale_share_links
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sale_share_links",
                schema: "islek");
        }
    }
}
