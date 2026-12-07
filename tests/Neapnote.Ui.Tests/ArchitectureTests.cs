using System.Reflection;

namespace Neapnote.Ui.Tests;

public class ArchitectureTests
{
    [Fact]
    public void Ui_does_not_reference_hosts_or_data()
    {
        var ui = Assembly.Load("Neapnote.Ui");

        var forbidden = new[] { "Neapnote.App", "Neapnote.DevHost", "Neapnote.DevTools", "Neapnote.Data" };
        var offenders = ui.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => forbidden.Contains(name))
            .ToList();

        Assert.Empty(offenders);
    }
}
