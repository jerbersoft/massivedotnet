using System.Xml.Linq;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Guards solution discovery of the offline tests and the repository-only tool.</summary>
public sealed class ProjectWiringTests
{
    /// <summary>Verifies the build and test discovery settings for both capture projects.</summary>
    [Fact]
    public void FixtureCaptureProjectsAreInTheSolutionAndOnlyTheTestProjectIsDiscoverable()
    {
        const string toolProject = "tools/MassiveDotNet.FixtureCapture/MassiveDotNet.FixtureCapture.csproj";
        const string testProject = "tests/MassiveDotNet.FixtureCapture.Tests/MassiveDotNet.FixtureCapture.Tests.csproj";

        string repositoryRoot = FindRepositoryRoot();
        XDocument solution = XDocument.Load(Path.Combine(repositoryRoot, "MassiveDotNet.slnx"));
        AssertSolutionProject(solution, "/tools/", toolProject);
        AssertSolutionProject(solution, "/tests/", testProject);

        XDocument tool = XDocument.Load(Path.Combine(repositoryRoot, toolProject));
        XDocument tests = XDocument.Load(Path.Combine(repositoryRoot, testProject));
        Assert.True(DeclaresNonPackable(tool), "The tool project must declare IsPackable=false unconditionally.");
        Assert.True(DeclaresNonPackable(tests), "The test project must declare IsPackable=false unconditionally.");
        Assert.DoesNotContain(tool.Descendants("IsTestProject"),
            property => string.Equals(property.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("true", Assert.Single(tests.Descendants("IsTestProject")).Value);
    }

    /// <summary>Rejects a declaration that disables packing only in Debug builds.</summary>
    [Theory]
    [InlineData("""<Project><PropertyGroup Condition="'$(Configuration)' == 'Debug'"><IsPackable>false</IsPackable></PropertyGroup></Project>""")]
    [InlineData("""<Project><PropertyGroup><IsPackable Condition="'$(Configuration)' == 'Debug'">false</IsPackable></PropertyGroup></Project>""")]
    public void ConditionalIsPackableDoesNotDisablePackingUnconditionally(string projectXml) =>
        Assert.False(DeclaresNonPackable(XDocument.Parse(projectXml)));

    private static bool DeclaresNonPackable(XDocument project) =>
        project.Descendants("IsPackable").ToArray() is [XElement { Value: "false", Parent: { } group } property] &&
        group.Name == "PropertyGroup" && group.Parent == project.Root &&
        group.Attribute("Condition") is null && property.Attribute("Condition") is null;

    private static void AssertSolutionProject(XDocument solution, string folder, string projectPath)
    {
        IEnumerable<string?> projects = solution.Descendants("Folder")
            .Where(element => (string?)element.Attribute("Name") == folder)
            .Elements("Project")
            .Select(project => (string?)project.Attribute("Path"));

        Assert.Contains(projectPath, projects);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MassiveDotNet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Could not locate the repository root (MassiveDotNet.slnx).");
    }
}
