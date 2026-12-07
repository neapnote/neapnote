using Neapnote.Core.Platform;

namespace Neapnote.Ui.Tests;

internal sealed class FakeClock(DateTimeOffset utcNow) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;

    public TimeZoneInfo LocalTimeZone { get; set; } = TimeZoneInfo.Utc;
}
