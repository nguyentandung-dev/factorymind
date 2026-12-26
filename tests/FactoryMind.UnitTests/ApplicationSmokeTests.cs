using System.Reflection;
using System.Runtime.Versioning;
using Xunit;

namespace FactoryMind.UnitTests;

public class ApplicationSmokeTests
{
    [Fact]
    public void ApplicationLoadsWithExpectedTargetFramework()
    {
        var application = Assembly.Load("FactoryMind.Application");
        var framework = application.GetCustomAttribute<TargetFrameworkAttribute>();
        Assert.Equal(".NETCoreApp,Version=v10.0", framework?.FrameworkName);
    }
}
