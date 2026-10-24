using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Islek.Infrastructure.Identity;

public sealed class IslekIdentityDbContext(DbContextOptions<IslekIdentityDbContext> options)
    : IdentityDbContext<IslekIdentityUser, IdentityRole<Guid>, Guid>(options)
{
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("identity");
        builder.Entity<IslekIdentityUser>().ToTable("users");
        builder.Entity<IslekIdentityUser>().Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
        builder.Entity<IslekIdentityUser>().HasIndex(x => x.NormalizedEmail).IsUnique();
        builder.Entity<IdentityRole<Guid>>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
    }

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, postgres =>
            postgres.MigrationsHistoryTable("__IdentityMigrationsHistory", "identity"));
}
