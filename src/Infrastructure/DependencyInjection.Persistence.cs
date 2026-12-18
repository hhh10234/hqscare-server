using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Infrastructure;

public static partial class DependencyInjection
{
    private static void AddDatabase(IServiceCollection services)
    {
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<DispatchDomainEventsInterceptor>();
        services.AddScoped<SoftDeleteGuardInterceptor>();
        services.AddScoped<InputCoordinationAuditInterceptor>();

        services.AddDbContext<ApplicationDbContext>((sp, options) =>
        {
            var auditableInterceptor = sp.GetRequiredService<AuditableEntityInterceptor>();
            var domainEventsInterceptor = sp.GetRequiredService<DispatchDomainEventsInterceptor>();
            var softDeleteGuardInterceptor = sp.GetRequiredService<SoftDeleteGuardInterceptor>();
            var extraInterceptors = sp.GetServices<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>();

            var config = sp.GetRequiredService<IConfiguration>();
            var connectionString = config.GetConnectionString("DefaultConnection");

            options.UseSqlServer(connectionString ?? string.Empty, sqlOptions =>
            {
                sqlOptions.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName);
                sqlOptions.UseNetTopologySuite();
            })
            .AddInterceptors(auditableInterceptor, domainEventsInterceptor, softDeleteGuardInterceptor, sp.GetRequiredService<InputCoordinationAuditInterceptor>())
            .AddInterceptors(extraInterceptors);
        });

        services.AddScoped<IDbContextFactory<ApplicationDbContext>>(sp =>
            new ScopedApplicationDbContextFactory(sp.GetRequiredService<DbContextOptions<ApplicationDbContext>>()));
    }

    private sealed class ScopedApplicationDbContextFactory(DbContextOptions<ApplicationDbContext> options)
        : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);

        public Task<ApplicationDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CreateDbContext());
        }
    }
}
