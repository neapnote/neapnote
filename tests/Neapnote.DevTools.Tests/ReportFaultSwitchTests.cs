using Neapnote.DevTools.Report;

namespace Neapnote.DevTools.Tests;

public class ReportFaultSwitchTests
{
    [Fact]
    public void A_fault_is_used_once()
    {
        var faults = new ReportFaultSwitch { Next = ReportFault.Pdf };

        Assert.Equal(ReportFault.Pdf, faults.Take());
        Assert.Equal(ReportFault.None, faults.Next);
        Assert.Equal(ReportFault.None, faults.Take());
    }
}
