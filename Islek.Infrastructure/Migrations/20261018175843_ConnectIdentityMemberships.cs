using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Islek.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ConnectIdentityMemberships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE POLICY own_memberships ON islek.memberships FOR SELECT
                    USING (user_id = NULLIF(current_setting('islek.user_id', true), '')::uuid);
                CREATE POLICY own_tenants ON islek.tenants FOR SELECT
                    USING (EXISTS (
                        SELECT 1 FROM islek.memberships m
                        WHERE m.tenant_id = tenants.id AND m.is_active
                          AND m.user_id = NULLIF(current_setting('islek.user_id', true), '')::uuid));
                CREATE POLICY own_profile ON islek.users FOR SELECT
                    USING (id = NULLIF(current_setting('islek.user_id', true), '')::uuid);
                CREATE POLICY register_own_profile ON islek.users FOR INSERT
                    WITH CHECK (id = NULLIF(current_setting('islek.user_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP POLICY own_tenants ON islek.tenants;
                DROP POLICY own_memberships ON islek.memberships;
                DROP POLICY own_profile ON islek.users;
                DROP POLICY register_own_profile ON islek.users;
                """);
        }
    }
}
