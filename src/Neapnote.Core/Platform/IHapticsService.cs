namespace Neapnote.Core.Platform;

/// <summary>The kinds of haptic feedback the Ui asks for; the host maps them to its own effects.</summary>
public enum HapticKind
{
    /// <summary>A value was set with a tap: a choice, a switch, a tag, a body region.</summary>
    Tap,

    /// <summary>A slider moved to the next step.</summary>
    Tick,

    /// <summary>A gesture took effect, e.g. the selection rectangle of the body map.</summary>
    Confirm,
}

/// <summary>
/// Short haptic feedback for inputs. The host must respect the system setting for touch feedback: when it is off,
/// nothing is felt, whatever the app setting says. Whether the app setting is on is checked by the caller.
/// </summary>
public interface IHapticsService
{
    void Perform(HapticKind kind);
}

/// <summary>Default for hosts without haptics (the browser).</summary>
public sealed class NoHaptics : IHapticsService
{
    public void Perform(HapticKind kind)
    {
    }
}
