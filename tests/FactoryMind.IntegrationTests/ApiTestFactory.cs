using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FactoryMind.IntegrationTests;

internal sealed class ApiTestFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Never inherit a developer's database. Outage tests override this with a closed port.
        builder.UseSetting("ConnectionStrings:FactoryMind", string.Empty);
    }
}
