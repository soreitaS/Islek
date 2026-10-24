using Islek.Domain.Tenancy;
using Islek.Infrastructure.Persistence;
using Islek.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Islek.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIslekPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddScoped<ITenantContext, UnresolvedTenantContext>();
        services.TryAddScoped<IUserContext, UnresolvedUserContext>();
        services.AddScoped<MembershipDirectory>();
        services.AddDbContext<IslekIdentityDbContext>(options =>
        {
            var connection = configuration.GetConnectionString("Islek")
                ?? throw new InvalidOperationException("ConnectionStrings__Islek bağlantı bilgisini tanımlayın.");
            IslekIdentityDbContext.Configure(options, connection);
        });
        services.AddDbContext<IslekDbContext>(options =>
        {
            var connectionString = configuration.GetConnectionString("Islek");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("ConnectionStrings__Islek bağlantı bilgisini tanımlayın.");
            options.UseNpgsql(connectionString);
        });
        services.AddHealthChecks().AddCheck<DatabaseReadinessCheck>("postgresql", tags: ["ready"]);
        return services;
    }
}
