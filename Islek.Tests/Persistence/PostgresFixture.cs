using Islek.Domain.Catalog;
using Islek.Domain.Parties;
using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Islek.Tests.Persistence;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ISLEK_TEST_ADMIN_CONNECTION")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ISLEK_TEST_APP_CONNECTION")))
            Skip = "Gerçek PostgreSQL testi için python3 scripts/dev-db.py test çalıştırın.";
    }
}

public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ISLEK_TEST_ADMIN_CONNECTION")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ISLEK_TEST_APP_CONNECTION")))
            Skip = "Gerçek PostgreSQL testi için python3 scripts/dev-db.py test çalıştırın.";
    }
}

public sealed record TestTenantContext(Guid? TenantId) : ITenantContext;
public sealed record SeededTenant(Guid TenantId, Guid UserId, Guid ProductId);

public sealed class PostgresFixture : IAsyncLifetime
{
    private string? _adminConnection;
    private string? _appConnection;
    private string? _controlConnection;
    private readonly string _database = "islek_test_" + Guid.NewGuid().ToString("N");
    public string AppConnectionString => _appConnection ?? throw new InvalidOperationException("Test bağlantısı yok.");

    public IslekIdentityDbContext IdentityContext(bool admin = false)
    {
        var options = new DbContextOptionsBuilder<IslekIdentityDbContext>();
        IslekIdentityDbContext.Configure(options, (admin ? _adminConnection : _appConnection)!);
        return new IslekIdentityDbContext(options.Options);
    }

    public async Task InitializeAsync()
    {
        var admin = Environment.GetEnvironmentVariable("ISLEK_TEST_ADMIN_CONNECTION");
        var app = Environment.GetEnvironmentVariable("ISLEK_TEST_APP_CONNECTION");
        if (string.IsNullOrWhiteSpace(admin) || string.IsNullOrWhiteSpace(app))
            return;

        var control = new NpgsqlConnectionStringBuilder(admin) { Database = "postgres" };
        _controlConnection = control.ConnectionString;
        await using var connection = new NpgsqlConnection(_controlConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE {_database}", connection);
        await command.ExecuteNonQueryAsync();
        _adminConnection = new NpgsqlConnectionStringBuilder(admin) { Database = _database }.ConnectionString;
        // Tek fiziksel bağlantıyla A → B → bağlamsız geçişi de test edilir.
        _appConnection = new NpgsqlConnectionStringBuilder(app) { Database = _database, MaxPoolSize = 1 }.ConnectionString;
        await MigrateAndGrantAsync();
    }

    public IslekDbContext Context(Guid? tenantId, bool admin = false) => new(
        new DbContextOptionsBuilder<IslekDbContext>()
            .UseNpgsql((admin ? _adminConnection : _appConnection)
                ?? throw new InvalidOperationException("Test bağlantısı tanımlı değil.")).Options,
        new TestTenantContext(tenantId));

    public async Task MigrateAndGrantAsync()
    {
        await using var identity = IdentityContext(admin: true);
        await identity.Database.MigrateAsync();
        await using var db = Context(null, admin: true);
        await db.Database.MigrateAsync();
        var username = new NpgsqlConnectionStringBuilder(_appConnection!).Username!;
        using var builder = new NpgsqlCommandBuilder();
        var role = builder.QuoteIdentifier(username);
        // Rol, test bağlantısının kullanıcı adından gelir; SQL kimliği olarak quote edilir.
        await db.Database.OpenConnectionAsync();
        await using var command = new NpgsqlCommand($"""
            GRANT USAGE ON SCHEMA islek TO {role};
            GRANT SELECT, INSERT, UPDATE, DELETE ON islek.tenants, islek.memberships, islek.products, islek.parties TO {role};
            GRANT SELECT, INSERT ON islek.goods_receipts, islek.goods_receipt_lines, islek.stock_movements, islek.party_movements, islek.receipt_outbox TO {role};
            GRANT SELECT, INSERT ON islek.sales, islek.sale_lines, islek.sale_outbox TO {role};
            GRANT SELECT, INSERT ON islek.sale_due_date_changes TO {role};
            GRANT SELECT, INSERT ON islek.product_card_changes TO {role};
            GRANT SELECT, INSERT ON islek.customer_collections, islek.collection_allocations, islek.collection_outbox TO {role};
            GRANT SELECT, INSERT ON islek.party_opening_balances, islek.party_opening_outbox TO {role};
            GRANT SELECT, INSERT ON islek.cash_counts, islek.cash_count_outbox TO {role};
            GRANT SELECT, INSERT ON islek.membership_access_changes TO {role};
            GRANT SELECT, INSERT ON islek.sale_payments, islek.payment_outbox TO {role};
            GRANT SELECT, INSERT ON islek.purchase_returns, islek.purchase_return_lines, islek.purchase_return_outbox TO {role};
            GRANT SELECT, INSERT ON islek.sale_returns, islek.sale_return_lines, islek.return_outbox TO {role};
            GRANT SELECT, INSERT ON islek.sale_refunds, islek.refund_outbox TO {role};
            GRANT SELECT, INSERT ON islek.supplier_refunds, islek.supplier_refund_outbox TO {role};
            GRANT SELECT, INSERT ON islek.supplier_payments, islek.supplier_payment_outbox TO {role};
            GRANT SELECT, INSERT ON islek.business_expenses, islek.expense_outbox TO {role};
            GRANT SELECT, INSERT ON islek.pos_commission_expenses TO {role};
            GRANT SELECT, INSERT ON islek.account_transfers, islek.transfer_outbox TO {role};
            GRANT SELECT, INSERT ON islek.financial_accounts, islek.account_movements, islek.account_outbox TO {role};
            GRANT SELECT, INSERT ON islek.stock_counts, islek.stock_count_outbox TO {role};
            GRANT SELECT, INSERT ON islek.sale_share_links TO {role};
            GRANT SELECT, INSERT ON islek.card_imports TO {role};
            GRANT UPDATE (revoked_at_utc, updated_at_utc) ON islek.sale_share_links TO {role};
            GRANT SELECT, INSERT ON islek.party_statement_share_links TO {role};
            GRANT UPDATE (revoked_at_utc, updated_at_utc) ON islek.party_statement_share_links TO {role};
            GRANT SELECT, INSERT ON islek.party_statement_share_access_logs TO {role};
            GRANT SELECT ON islek.users, public."__EFMigrationsHistory" TO {role};
            GRANT INSERT ON islek.users TO {role};
            GRANT SELECT, INSERT ON islek.customer_work_states, islek.customer_contacts, islek.customer_payment_promises,
                islek.customer_promise_revisions, islek.customer_follow_ups, islek.customer_work_commands TO {role};
            GRANT UPDATE (revision, updated_at_utc) ON islek.customer_work_states TO {role};
            GRANT SELECT, INSERT ON islek.customer_reminder_attempts TO {role};
            GRANT UPDATE (user_reported_sent_at_utc, updated_at_utc) ON islek.customer_reminder_attempts TO {role};
            GRANT UPDATE (current_revision, current_status, updated_at_utc) ON islek.customer_payment_promises TO {role};
            GRANT UPDATE (follow_up_on, action, instruction, contact_id, promise_id, revision, completed_at_utc,
                completed_by_user_id, completion_outcome, completion_note, updated_at_utc) ON islek.customer_follow_ups TO {role};
            GRANT USAGE ON SCHEMA identity TO {role};
            GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA identity TO {role};
            GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA identity TO {role};
            REVOKE INSERT, UPDATE, DELETE ON identity."__IdentityMigrationsHistory" FROM {role};
            """, (NpgsqlConnection)db.Database.GetDbConnection());
        await command.ExecuteNonQueryAsync();
    }

    public async Task<SeededTenant> SeedTenantAsync(bool withFinancialAccounts = false)
    {
        var tenant = Guid.NewGuid();
        var user = Guid.NewGuid();
        var product = Guid.NewGuid();
        await using var db = Context(tenant, admin: true);
        db.Tenants.Add(new Tenant(tenant, "Pilot işletme"));
        db.Users.Add(new UserAccount(user, "İşletme sahibi"));
        db.Memberships.Add(new TenantMembership(Guid.NewGuid(), tenant, user, MembershipRole.Owner));
        db.Products.Add(new Product(product, tenant, "KILIF-01", "Telefon kılıfı", "8680000000001"));
        db.Parties.Add(new Party(Guid.NewGuid(), tenant, "CARI-01", "Pilot cari", true, true));
        await db.SaveChangesAsync();
        if (withFinancialAccounts) await TestFinancialAccounts.SeedAsync(db, tenant, user);
        return new SeededTenant(tenant, user, product);
    }

    public async Task DisposeAsync()
    {
        if (_controlConnection is null)
            return;
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(_controlConnection);
        await connection.OpenAsync();
        // Yalnızca bu fixture'ın rastgele adla oluşturduğu test veritabanı kaldırılır.
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS {_database} WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
}
