namespace Neapnote.Core.Platform;

/// <summary>The clock dialog of the platform. Without one (browser) the Ui uses a plain time input.</summary>
public interface ITimePickerService
{
    bool IsAvailable { get; }

    /// <summary>Asks for a clock time starting at <paramref name="initial"/>; null when the person cancels.</summary>
    Task<TimeOnly?> PickAsync(TimeOnly initial);
}

/// <summary>Default for hosts without a clock dialog.</summary>
public sealed class NoTimePicker : ITimePickerService
{
    public bool IsAvailable => false;

    public Task<TimeOnly?> PickAsync(TimeOnly initial) => Task.FromResult<TimeOnly?>(null);
}
