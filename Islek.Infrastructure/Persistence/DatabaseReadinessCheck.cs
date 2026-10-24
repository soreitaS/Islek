using Microsoft.EntityFrameworkCore;
using Islek.Infrastructure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Islek.Infrastructure.Persistence;

internal sealed class DatabaseReadinessCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IslekDbContext>();
            if (!await db.Database.CanConnectAsync(cancellationToken))
                return HealthCheckResult.Unhealthy("PostgreSQL bağlantısı kurulamadı.");
            var restrictedRole = await db.Database.SqlQueryRaw<bool>("""
                SELECT (NOT rolsuper AND NOT rolbypassrls) AS "Value"
                FROM pg_roles WHERE rolname = current_user
                """).SingleAsync(cancellationToken);
            if (!restrictedRole)
                return HealthCheckResult.Unhealthy("API bağlantısı RLS'yi atlayabilen bir rol kullanıyor.");
            if ((await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                return HealthCheckResult.Unhealthy("Uygulanmamış veritabanı migration'ı var.");
            var identity = scope.ServiceProvider.GetRequiredService<IslekIdentityDbContext>();
            if ((await identity.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                return HealthCheckResult.Unhealthy("Uygulanmamış kimlik migration'ı var.");
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Bağlantı bilgisini sağlık yanıtına taşımayın.
            return HealthCheckResult.Unhealthy("Veritabanı hazır değil.");
        }
    }
}
