using Microsoft.Extensions.DependencyInjection;

namespace FactoryMind.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        // Register external adapters here as application contracts are introduced.
        return services;
    }
}
