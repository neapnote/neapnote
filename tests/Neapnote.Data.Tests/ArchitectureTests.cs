using System.Reflection;

namespace Neapnote.Data.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Data_does_not_reference_ui_or_hosts()
    {
        var data = Assembly.Load("Neapnote.Data");

        var forbidden = new[] { "Neapnote.Ui", "Neapnote.App", "Neapnote.DevHost", "Neapnote.DevTools" };
        var offenders = data.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => forbidden.Contains(name))
            .ToList();

        Assert.Empty(offenders);
    }
}
