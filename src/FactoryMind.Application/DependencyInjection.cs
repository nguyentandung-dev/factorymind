using FactoryMind.Application.SystemInfo;
using Microsoft.Extensions.DependencyInjection;

namespace FactoryMind.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services) =>
        services.AddSingleton<SystemInfoService>();
}
