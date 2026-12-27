using FactoryMind.Application.Administration;
using FactoryMind.Infrastructure.Organization;
using FactoryMind.Application.Identity;
using FactoryMind.Infrastructure.Identity;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace FactoryMind.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddIdentityCore<IdentityUser<Guid>>(options =>
        {
            options.Password.RequiredLength = 14;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        }).AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<FactoryMindDbContext>();
        services.AddScoped<Reporting>();
        services.AddScoped<NotificationDelivery>();
        services.AddScoped<IAccounts, Accounts>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<IOrganization, OrganizationDirectory>();
        services.AddScoped<Application.Assets.Contracts.IAssets, Assets.AssetDirectory>();
        services.AddScoped<Application.Incidents.Contracts.IIncidents, Incidents.IncidentDirectory>();
        services.AddScoped<Application.Incidents.Contracts.IIncidentLinks, Incidents.IncidentDirectory>();
        services.AddScoped<Application.WorkOrders.Contracts.IWorkOrders, WorkOrders.OrderDirectory>();
        services.AddScoped<Application.WorkOrders.Contracts.IScheduledOrders, WorkOrders.OrderDirectory>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<Application.Maintenance.Contracts.IPlans, Maintenance.Plans>();
        services.AddScoped<Application.Maintenance.Contracts.IGeneration, Maintenance.Generation>();
        services.AddScoped<Application.WorkOrders.Contracts.IMaterialsOrders, WorkOrders.OrderDirectory>();
        services.AddScoped<Application.SpareParts.Contracts.IParts, SpareParts.Parts>();
        services.AddScoped<Application.Knowledge.Contracts.IDocuments, Knowledge.Documents>();
        services.AddSingleton<Application.Knowledge.Contracts.IPdfParser, Knowledge.PdfParser>();
        services.AddSingleton<Application.Knowledge.Contracts.IEmbeddingClient>(_ => new Knowledge.OfflineEmbeddings(configuration));
        services.AddScoped<Application.Knowledge.Contracts.IIngestion, Knowledge.Ingestion>();
        services.AddScoped<Application.Copilot.IChat, Copilot.Chat>();
        services.AddScoped<Application.Copilot.IIncidentAssistance, Copilot.IncidentAssistance>();
        Copilot.Inference.Register(services, configuration);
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
