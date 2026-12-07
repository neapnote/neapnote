namespace Neapnote.Core.Health;

/// <summary>
/// How often the start sheet "Health Connect without access" was shown (setting <c>hc.accessPrompt</c>, never in a
/// backup). Empty once the state is clear again: access granted or Health Connect switched off.
/// </summary>
public sealed record HealthAccessPromptState(int Count, DateOnly? LastShownDay)
{
    public static HealthAccessPromptState Empty { get; } = new(0, null);
}

/// <summary>
/// When the start sheet asks again: Health Connect on but nothing granted is a state in which the app
/// silently does nothing, so it is named, but without nagging: at most once a day and three times in all; the third
/// time says that it is the last one.
/// </summary>
public static class HealthAccessPrompt
{
    public const int MaxTimes = 3;

    public static bool IsDue(HealthAccessPromptState state, DateOnly today) =>
        state.Count < MaxTimes && state.LastShownDay != today;

    /// <summary>The state after showing the sheet today.</summary>
    public static HealthAccessPromptState Shown(HealthAccessPromptState state, DateOnly today) =>
        new(state.Count + 1, today);

    /// <summary>Whether the sheet about to be shown with <paramref name="state"/> is the last one.</summary>
    public static bool IsLast(HealthAccessPromptState state) => state.Count + 1 >= MaxTimes;
}
