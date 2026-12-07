using Neapnote.Core.Platform;

namespace Neapnote.Core.Tests.Fakes;

public sealed class FakeClock(DateTimeOffset utcNow, TimeZoneInfo? localTimeZone = null) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = utcNow.ToUniversalTime();

    public TimeZoneInfo LocalTimeZone { get; set; } = localTimeZone ?? TimeZoneInfo.Utc;

    public void Advance(TimeSpan by) => UtcNow += by;
}
