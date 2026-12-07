using System.Text;
using Neapnote.Core.Modules;
using Neapnote.Data.Crypto;

namespace Neapnote.Data.Tests.Crypto;

public class AssociatedDataTests
{
    [Fact]
    public void Entry_format_is_stable()
    {
        var id = Guid.Parse("0192F0A1-2B3C-7D4E-8F90-A1B2C3D4E5F6");

        var ad = AssociatedData.ForEntry(id, new DateOnly(2026, 3, 9), ModuleId.Sleep, 1);

        Assert.Equal("neapnote/v1/entry|0192f0a1-2b3c-7d4e-8f90-a1b2c3d4e5f6|2026-03-09|sleep|1",
            Encoding.UTF8.GetString(ad));
    }

    [Fact]
    public void Setting_format_is_stable()
    {
        Assert.Equal("neapnote/v1/settings|ui.language", Encoding.UTF8.GetString(AssociatedData.ForSetting("ui.language")));
    }
}
