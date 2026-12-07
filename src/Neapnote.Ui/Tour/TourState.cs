using Neapnote.Core.CheckIn;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;

namespace Neapnote.Ui.Tour;

/// <summary>The running tour. It lives in memory only: closing the app ends it, and nothing about it is stored.</summary>
public sealed class TourState(IAppSettingsService settings, IHealthDataSource health)
{
    private IReadOnlyList<TourStep> _steps = [];

    /// <summary>Raised on every start, step change and end.</summary>
    public event Action? Changed;

    public bool IsRunning => _steps.Count > 0;

    public int StepIndex { get; private set; }

    public int StepCount => _steps.Count;

    public TourStep? Current => IsRunning ? _steps[StepIndex] : null;

    public bool IsFirst => StepIndex == 0;

    public bool IsLast => StepIndex == _steps.Count - 1;

    /// <summary>Whether the step before or after the current one is on the same screen.</summary>
    public bool StaysOnScreen(int offset)
    {
        var index = StepIndex + offset;
        return IsRunning && index >= 0 && index < _steps.Count && _steps[index].Route == _steps[StepIndex].Route;
    }

    /// <summary>Starts from the first step with the cards the Today screen shows right now.</summary>
    public void Start(TourKind kind)
    {
        var cards = settings.Current.EnabledModules
            .Select(m => m.Module)
            .Where(CheckInModules.IsSupported)
            .ToList();
        _steps = TourPlan.For(kind, cards, health.Availability == HealthAvailability.Available);
        StepIndex = 0;
        Changed?.Invoke();
    }

    /// <summary>Goes to the next step; after the last one the tour ends.</summary>
    public void Next()
    {
        if (!IsRunning)
        {
            return;
        }

        if (IsLast)
        {
            End();
            return;
        }

        StepIndex++;
        Changed?.Invoke();
    }

    public void Back()
    {
        if (!IsRunning || IsFirst)
        {
            return;
        }

        StepIndex--;
        Changed?.Invoke();
    }

    public void End()
    {
        if (!IsRunning)
        {
            return;
        }

        _steps = [];
        StepIndex = 0;
        Changed?.Invoke();
    }
}
