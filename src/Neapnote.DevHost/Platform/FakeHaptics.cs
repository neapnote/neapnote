using Neapnote.Core.Platform;

namespace Neapnote.DevHost.Platform;

/// <summary>A browser has nothing to feel; the kind goes to the debug log so that the wiring can be watched.</summary>
internal sealed partial class FakeHaptics(ILogger<FakeHaptics> logger) : IHapticsService
{
    public void Perform(HapticKind kind) => Performed(logger, kind);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Haptic feedback {Kind}.")]
    private static partial void Performed(ILogger logger, HapticKind kind);
}
