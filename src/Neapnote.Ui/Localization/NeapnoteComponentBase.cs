using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Settings;

namespace Neapnote.Ui.Localization;

/// <summary>
/// Base class for all Ui components (set in <c>_Imports.razor</c>). It renders the component again when the
/// language or any setting changes, so open pages keep their state while their texts switch.
/// It is also the only <see cref="IAsyncDisposable"/> of a component: Blazor then calls nothing but
/// <see cref="DisposeAsync"/>, which runs the component's own <see cref="DisposeAsyncCore"/> and always unsubscribes.
/// A component that implemented the interface itself would skip <see cref="Dispose()"/> and stay subscribed.
/// </summary>
public abstract class NeapnoteComponentBase : ComponentBase, IDisposable, IAsyncDisposable
{
    private bool _subscribed;

    [Inject]
    private CultureService Culture { get; set; } = default!;

    [Inject]
    private IAppSettingsService AppSettings { get; set; } = default!;

    [Inject]
    private ILogger<NeapnoteComponentBase> SaveLogger { get; set; } = default!;

    /// <summary>
    /// How many writes through <see cref="TrySaveAsync"/> have failed. A switch, box or field whose browser state has
    /// already changed takes it as <c>@key</c>: after a failure it is built anew and shows the stored value again.
    /// </summary>
    protected int SaveFailures { get; private set; }

    /// <summary>
    /// The chosen language, for every date, time and number the component formats. Never use the culture of the
    /// thread: in the app, Blazor renders on the Android main thread, which keeps the device language.
    /// </summary>
    protected System.Globalization.CultureInfo UiCulture => Culture.Current;

    /// <summary>
    /// Runs a write of a setting from a handler. A failure is logged (component and error type only) instead of
    /// ending in the error bar; the component then renders the stored state again.
    /// </summary>
    /// <returns>False if the write failed.</returns>
    protected async Task<bool> TrySaveAsync(Func<Task> write)
    {
        try
        {
            await write();
            return true;
        }
        catch (Exception ex)
        {
            SaveFailures++;
            SettingsSaveLog.SaveFailed(SaveLogger, GetType().Name, ex.GetType().Name);
            return false;
        }
    }

    public override Task SetParametersAsync(ParameterView parameters)
    {
        if (!_subscribed)
        {
            _subscribed = true;
            Culture.Changed += OnChanged;
            AppSettings.Changed += OnChanged;
        }

        return base.SetParametersAsync(parameters);
    }

    public void Dispose()
    {
        if (_subscribed)
        {
            _subscribed = false;
            Culture.Changed -= OnChanged;
            AppSettings.Changed -= OnChanged;
        }

        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await DisposeAsyncCore();
        }
        finally
        {
            Dispose();
        }
    }

    protected virtual void Dispose(bool disposing)
    {
    }

    /// <summary>The asynchronous part of the component's cleanup, such as releasing its script module.</summary>
    protected virtual ValueTask DisposeAsyncCore() => ValueTask.CompletedTask;

    private void OnChanged() => _ = InvokeAsync(StateHasChanged);
}

internal static partial class SettingsSaveLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Saving a setting in {Component} failed with {ErrorType}; the stored value stays.")]
    public static partial void SaveFailed(ILogger logger, string component, string errorType);
}
