using System.Xml.Linq;

namespace Neapnote.Core.Tests;

/// <summary>Release assemblies must not carry the build machine's folders, a commit id or a repository address.</summary>
public class BuildPropertiesTests
{
    [Fact]
    public void Release_maps_the_repository_folder_to_a_neutral_path()
    {
        var props = XDocument.Load(Path.Combine(RepositoryRoot(), "Directory.Build.props"));

        var pathMap = props.Descendants("PropertyGroup")
            .Where(group => (string?)group.Attribute("Condition") == "'$(Configuration)' == 'Release'")
            .Select(group => (string?)group.Element("PathMap"))
            .SingleOrDefault(value => value is not null);

        Assert.Equal("$(MSBuildThisFileDirectory)=/neapnote/", pathMap);
    }

    [Theory]
    [InlineData("IncludeSourceRevisionInInformationalVersion")]
    [InlineData("EnableSourceLink")]
    public void Release_leaves_out_the_commit_and_the_repository(string property)
    {
        Assert.Equal("false", ReleaseProperty(property));
    }

    private static string? ReleaseProperty(string name)
    {
        var props = XDocument.Load(Path.Combine(RepositoryRoot(), "Directory.Build.props"));
        return props.Descendants("PropertyGroup")
            .Where(group => (string?)group.Attribute("Condition") == "'$(Configuration)' == 'Release'")
            .Select(group => (string?)group.Element(name))
            .SingleOrDefault(value => value is not null);
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new FileNotFoundException("Neapnote.slnx");
    }
}
