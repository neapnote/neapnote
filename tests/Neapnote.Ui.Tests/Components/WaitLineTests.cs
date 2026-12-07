using Bunit;
using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class WaitLineTests : UiTestContext
{
    [Fact]
    public void The_line_appears_after_its_delay_and_later_says_that_it_can_take_a_while()
    {
        var cut = Render<WaitLine>(p => p.Add(w => w.Active, true).Add(w => w.Text, "Analysing …")
            .Add(w => w.ShowAfter, TimeSpan.FromMilliseconds(100)).Add(w => w.LongAfter, TimeSpan.FromMilliseconds(400)));

        Assert.Equal("", cut.Find("[role=status]").TextContent.Trim());
        cut.WaitForAssertion(() => Assert.Equal("Analysing …", cut.Find("[role=status]").TextContent.Trim()));
        cut.WaitForAssertion(() => Assert.Equal("Analysing … This can take a while.", cut.Find("[role=status]").TextContent.Trim()));
    }

    [Fact]
    public void Without_a_delay_the_line_shows_at_once_and_empties_when_done()
    {
        var cut = Render<WaitLine>(p => p.Add(w => w.Active, true).Add(w => w.Text, "Deleting …"));

        Assert.Equal("Deleting …", cut.Find("[role=status]").TextContent.Trim());

        cut.Render(p => p.Add(w => w.Active, false));

        Assert.Equal("", cut.Find("[role=status]").TextContent.Trim());
    }
}
