using System.Globalization;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;

namespace Neapnote.Ui.Localization;

/// <summary>
/// The single source of the UI culture. It follows <see cref="AppPreferences.Culture"/> and tells components
/// when to render again, so a language change needs no restart. Until the settings are loaded it shows the language
/// of the <see cref="IStartupCultureHint"/>, and it keeps the hint in step with the loaded choice.
/// </summary>
public sealed class CultureService : IDisposable
{
    private readonly IAppSettingsService _settings;
    private readonly IStartupCultureHint _hint;
    private readonly CultureInfo _system;
    private readonly Lock _hintGate = new();
    private CultureInfo _current;
    private string? _hinted;

    public CultureService(IAppSettingsService settings, IStartupCultureHint hint, CultureInfo? systemCulture = null)
    {
        _settings = settings;
        _hint = hint;
        _system = systemCulture ?? CultureInfo.CurrentUICulture;
        _hinted = StartupCultureHint.Normalize(hint.Read());
        _current = UiCultures.Resolve(settings.IsLoaded ? settings.Current.Preferences.Culture : _hinted, _system);
        Apply(_current);
        settings.Changed += OnSettingsChanged;
        if (settings.IsLoaded)
        {
            UpdateHint(settings.Current.Preferences.Culture);
        }
    }

    public CultureInfo Current => Volatile.Read(ref _current);

    public event Action? Changed;

    public void Dispose() => _settings.Changed -= OnSettingsChanged;

    private void OnSettingsChanged()
    {
        if (!_settings.IsLoaded)
        {
            return;
        }

        UpdateHint(_settings.Current.Preferences.Culture);
        var resolved = UiCultures.Resolve(_settings.Current.Preferences.Culture, _system);
        if (resolved.Name == Current.Name)
        {
            return;
        }

        Volatile.Write(ref _current, resolved);
        Apply(resolved);
        Changed?.Invoke();
    }

    private void UpdateHint(string? choice)
    {
        lock (_hintGate)
        {
            if (choice == _hinted)
            {
                return;
            }

            _hint.Write(choice);
            _hinted = choice;
        }
    }

    // Best effort for formatting on threads the localizer does not scope, e.g. dates rendered by components.
    private static void Apply(CultureInfo culture)
    {
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
