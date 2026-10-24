using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCardImports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "card_imports",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    request_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    row_count = table.Column<int>(type: "integer", nullable: false),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_card_imports", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_card_import", "kind IN ('products', 'parties') AND row_count BETWEEN 1 AND 500 AND length(request_hash) = 64");
                    table.ForeignKey(
                        name: "FK_card_imports_memberships_tenant_id_created_by_user_id",
                        columns: x => new { x.tenant_id, x.created_by_user_id },
                        principalSchema: "islek",
                        principalTable: "memberships",
                        principalColumns: new[] { "tenant_id", "user_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_card_imports_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_card_imports_tenant_id_created_by_user_id",
                schema: "islek",
                table: "card_imports",
                columns: new[] { "tenant_id", "created_by_user_id" });
            migrationBuilder.Sql("""
                ALTER TABLE islek.card_imports ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.card_imports FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON islek.card_imports
                    USING (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "card_imports",
                schema: "islek");
        }
    }
}
