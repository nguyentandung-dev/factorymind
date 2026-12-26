using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FactoryMind.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var checks = services.AddHealthChecks();
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("FactoryMind")))
            checks.AddCheck("postgresql", () => HealthCheckResult.Unhealthy());
        else
            checks.AddDbContextCheck<FactoryMindDbContext>("postgresql");

        return services.AddDbContext<FactoryMindDbContext>(options =>
        {
            var connection = configuration.GetConnectionString("FactoryMind");
            if (string.IsNullOrWhiteSpace(connection))
                throw new InvalidOperationException("ConnectionStrings:FactoryMind is required for database access.");

            options.UseNpgsql(connection);
        });
    }
}
