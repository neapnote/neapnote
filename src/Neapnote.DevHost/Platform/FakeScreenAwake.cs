using Neapnote.Core.Platform;

namespace Neapnote.DevHost.Platform;

/// <summary>A browser has no screen timeout; the counter goes to the debug log so that the wiring can be watched.</summary>
internal sealed partial class FakeScreenAwake : IScreenAwake
{
    private readonly ScreenAwakeCounter _counter;

    public FakeScreenAwake(ILogger<FakeScreenAwake> logger) =>
        _counter = new ScreenAwakeCounter(on => Changed(logger, on));

    public IDisposable KeepOn() => _counter.Acquire();

    [LoggerMessage(Level = LogLevel.Debug, Message = "Keep screen on: {On}.")]
    private static partial void Changed(ILogger logger, bool on);
}
