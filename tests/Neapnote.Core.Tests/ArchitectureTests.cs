using System.Reflection;

namespace Neapnote.Core.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Core_references_only_the_base_class_library()
    {
        var core = Assembly.Load("Neapnote.Core");

        var offenders = core.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => !IsBaseClassLibrary(name))
            .ToList();

        Assert.Empty(offenders);
    }

    private static bool IsBaseClassLibrary(string name) =>
        name is "mscorlib" or "netstandard"
        || name.StartsWith("System", StringComparison.Ordinal);
}
