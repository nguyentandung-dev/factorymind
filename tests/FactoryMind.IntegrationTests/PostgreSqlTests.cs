using FactoryMind.Infrastructure;
using FactoryMind.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Xunit;

namespace FactoryMind.IntegrationTests;

public class PostgreSqlTests
{
    [Fact]
    public async Task FreshDatabaseConnectsAndAppliesBaselineExactlyOnce()
    {
        await using var postgres = new PostgreSqlBuilder("pgvector/pgvector:pg16@sha256:e6d8e5e37ceb25639628e11ca011b90ff6f2b7beb9c2698b2575f3b0038a4c30")
            .WithPassword(Guid.NewGuid().ToString("N"))
            .Build();
        await postgres.StartAsync();

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:FactoryMind"] = postgres.GetConnectionString()
            }).Build();
        await using var provider = new ServiceCollection()
            .AddInfrastructure(configuration)
            .BuildServiceProvider(validateScopes: true);

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        Assert.True(await db.Database.CanConnectAsync());
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
        var expected = db.Database.GetMigrations().ToArray();
        Assert.Contains(expected, id => id.EndsWith("_Baseline", StringComparison.Ordinal));

        await db.Database.MigrateAsync("20261226133235_AccountDirectoryAndOrganization");
        Assert.Contains("20261226145038_AssetManagement", await db.Database.GetPendingMigrationsAsync());
        var factory = new FactoryMind.Infrastructure.Identity.Factory { Name = "Upgrade site" };
        db.Add(factory);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await db.Database.MigrateAsync("20261226145038_AssetManagement");
        Assert.Contains("20261226161021_IncidentManagement", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261226161021_IncidentManagement");
        Assert.Contains("20261226164240_CorrectiveWorkOrders", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261226164240_CorrectiveWorkOrders");
        Assert.Contains("20261226170242_WorkExecution", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261226170242_WorkExecution");
        Assert.Contains("20261227103940_PreventiveMaintenance", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261227103940_PreventiveMaintenance");
        Assert.Contains("20261227112158_SparePartsAndCosts", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261227112158_SparePartsAndCosts");
        Assert.Contains("20261227120948_DocumentLibrary", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261227120948_DocumentLibrary");
        Assert.Contains("20261227122903_KnowledgeIngestion", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261227122903_KnowledgeIngestion");
        Assert.Contains("20261227142213_CopilotChat", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync("20261227142213_CopilotChat");
        Assert.Contains("20261227143213_IncidentAssistance", await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync();
        Assert.Equal(factory.Name, (await db.FindAsync<FactoryMind.Infrastructure.Identity.Factory>(factory.Id))!.Name);
        Assert.Equal(expected, await db.Database.GetAppliedMigrationsAsync());

        await using var secondScope = provider.CreateAsyncScope();
        var second = secondScope.ServiceProvider.GetRequiredService<FactoryMindDbContext>();
        await second.Database.MigrateAsync();
        Assert.Equal(expected, await second.Database.GetAppliedMigrationsAsync());
        Assert.Empty(await second.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task MissingConfigurationFailsBeforeConnecting()
    {
        await using var provider = new ServiceCollection()
            .AddInfrastructure(new ConfigurationBuilder().Build())
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var error = Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<FactoryMindDbContext>());
        Assert.Contains("ConnectionStrings:FactoryMind", error.Message);
    }
}
