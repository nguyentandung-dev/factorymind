using System.Reflection;
using Xunit;

namespace FactoryMind.ArchitectureTests;

public class DependencyTests
{
    [Fact]
    public void DomainDoesNotDependOnOtherFactoryMindAssemblies()
    {
        var references = Assembly.Load("FactoryMind.Domain").GetReferencedAssemblies();
        Assert.DoesNotContain(references, reference =>
            reference.Name?.StartsWith("FactoryMind.", StringComparison.Ordinal) == true);
    }
}
