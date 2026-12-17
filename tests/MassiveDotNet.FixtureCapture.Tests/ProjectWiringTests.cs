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
        Assert.Equal("false", Assert.Single(tool.Descendants("IsPackable")).Value);
        Assert.Equal("false", Assert.Single(tests.Descendants("IsPackable")).Value);
        Assert.DoesNotContain(tool.Descendants("IsTestProject"),
            property => string.Equals(property.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("true", Assert.Single(tests.Descendants("IsTestProject")).Value);
    }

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
