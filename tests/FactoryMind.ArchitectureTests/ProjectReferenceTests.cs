using System.Xml.Linq;
using Xunit;

namespace FactoryMind.ArchitectureTests;

public class ProjectReferenceTests
{
    private static readonly string Root = FindRoot();

    [Theory]
    [InlineData("Domain", "")]
    [InlineData("Application", "Domain")]
    [InlineData("Infrastructure", "Application")]
    [InlineData("Api", "Application,Infrastructure")]
    [InlineData("Worker", "Application,Infrastructure")]
    public void LayerHasOnlyApprovedReferences(string layer, string dependencies)
    {
        var expected = dependencies.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(ProjectPath).Order(StringComparer.Ordinal).ToArray();
        var actual = References(ProjectPath(layer)).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ProjectGraphIsAcyclic()
    {
        var visited = new HashSet<string>();
        var path = new List<string>();

        void Visit(string project)
        {
            Assert.False(path.Contains(project), $"Cycle: {string.Join(" -> ", path)} -> {project}");
            if (!visited.Add(project))
                return;

            path.Add(project);
            foreach (var reference in References(project))
                Visit(reference);
            path.RemoveAt(path.Count - 1);
        }

        foreach (var folder in new[] { "src", "tests" })
        foreach (var project in Directory.GetFiles(Path.Combine(Root, folder), "*.csproj", SearchOption.AllDirectories))
            Visit(project);
    }

    private static string ProjectPath(string layer) =>
        Path.Combine(Root, "src", $"FactoryMind.{layer}", $"FactoryMind.{layer}.csproj");

    private static IEnumerable<string> References(string project)
    {
        var directory = Path.GetDirectoryName(project)!;
        return XDocument.Load(project).Descendants("ProjectReference")
            .Select(element => Path.GetFullPath(
                element.Attribute("Include")!.Value.Replace('\\', '/'), directory));
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "FactoryMind.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("FactoryMind.sln not found");
    }
}
