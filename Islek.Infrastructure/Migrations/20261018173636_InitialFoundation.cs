using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "islek");

            migrationBuilder.CreateTable(
                name: "tenants",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenants", x => x.id);
                    table.CheckConstraint("ck_tenants_name", "btrim(name) <> ''");
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_users", x => x.id);
                    table.CheckConstraint("ck_users_display_name", "btrim(display_name) <> ''");
                });

            migrationBuilder.CreateTable(
                name: "parties",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    is_customer = table.Column<bool>(type: "boolean", nullable: false),
                    is_supplier = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parties", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_parties_code", "btrim(code) <> ''");
                    table.CheckConstraint("ck_parties_name", "btrim(name) <> ''");
                    table.CheckConstraint("ck_parties_role", "is_customer OR is_supplier");
                    table.ForeignKey(
                        name: "FK_parties_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "products",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    barcode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    tax_rate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    price_mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    currency_code = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_products", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_products_barcode", "barcode IS NULL OR btrim(barcode) <> ''");
                    table.CheckConstraint("ck_products_currency", "currency_code = 'TRY'");
                    table.CheckConstraint("ck_products_kind", "kind IN ('Stock', 'Service')");
                    table.CheckConstraint("ck_products_name", "btrim(name) <> ''");
                    table.CheckConstraint("ck_products_price_mode", "price_mode IN ('TaxInclusive', 'TaxExclusive')");
                    table.CheckConstraint("ck_products_sku", "btrim(sku) <> ''");
                    table.CheckConstraint("ck_products_tax_rate", "tax_rate BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_products_unit", "btrim(unit) <> ''");
                    table.CheckConstraint("ck_products_unit_price", "unit_price BETWEEN 0 AND 1000000000");
                    table.ForeignKey(
                        name: "FK_products_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "memberships",
                schema: "islek",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_memberships", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_memberships_role", "role IN ('Owner', 'Employee')");
                    table.ForeignKey(
                        name: "FK_memberships_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalSchema: "islek",
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_memberships_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "islek",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_memberships_tenant_id_user_id",
                schema: "islek",
                table: "memberships",
                columns: new[] { "tenant_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_memberships_user_id",
                schema: "islek",
                table: "memberships",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_parties_tenant_id_code",
                schema: "islek",
                table: "parties",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_products_tenant_id_barcode",
                schema: "islek",
                table: "products",
                columns: new[] { "tenant_id", "barcode" },
                unique: true,
                filter: "barcode IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_products_tenant_id_sku",
                schema: "islek",
                table: "products",
                columns: new[] { "tenant_id", "sku" },
                unique: true);

            // EF filtreleri atlandığında da normal uygulama rolünde tenant sınırını korur.
            foreach (var table in new[] { "tenants", "memberships", "products", "parties" })
            {
                var column = table == "tenants" ? "id" : "tenant_id";
                migrationBuilder.Sql($"""
                    ALTER TABLE islek.{table} ENABLE ROW LEVEL SECURITY;
                    ALTER TABLE islek.{table} FORCE ROW LEVEL SECURITY;
                    CREATE POLICY tenant_isolation ON islek.{table}
                        USING ({column} = NULLIF(current_setting('islek.tenant_id', true), '')::uuid)
                        WITH CHECK ({column} = NULLIF(current_setting('islek.tenant_id', true), '')::uuid);
                    """);
            }

            // Ortak kullanıcı profili yalnızca mevcut işletmenin üyeleri için okunabilir.
            // Kullanıcı oluşturma/değiştirme kimlik yönetimi akışına ayrılmıştır.
            migrationBuilder.Sql("""
                ALTER TABLE islek.users ENABLE ROW LEVEL SECURITY;
                ALTER TABLE islek.users FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_member_visibility ON islek.users FOR SELECT
                    USING (EXISTS (
                        SELECT 1 FROM islek.memberships m
                        WHERE m.user_id = users.id
                          AND m.tenant_id = NULLIF(current_setting('islek.tenant_id', true), '')::uuid));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // users politikası memberships tablosuna bağlıdır; tablo düşmeden kaldırılır.
            migrationBuilder.Sql("DROP POLICY tenant_member_visibility ON islek.users;");

            migrationBuilder.DropTable(
                name: "memberships",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "parties",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "products",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "users",
                schema: "islek");

            migrationBuilder.DropTable(
                name: "tenants",
                schema: "islek");
        }
    }
}
