using System.Globalization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Ui.Localization;

namespace Neapnote.Ui.Tests;

/// <summary>A bUnit context wired like a host: in-memory settings, the real Ui services, English system language.</summary>
public abstract class UiTestContext : BunitContext
{
    protected UiTestContext()
    {
        Repository = new InMemorySettingsRepository();
        Services.AddSingleton<ISettingsRepository>(Repository);

        // 2026-10-28 is "today" in every test; registered before AddNeapnoteUi so that its default clock is skipped.
        Clock = new FakeClock(new DateTimeOffset(2026, 10, 28, 9, 0, 0, TimeSpan.Zero));
        Services.AddSingleton<IClock>(Clock);
        Services.AddSingleton(EntryChanges);
        EntryRepository = new InMemoryEntryRepository(EntryChanges);
        Services.AddSingleton<Neapnote.Core.Storage.IEntryRepository>(EntryRepository);
        Services.AddSingleton(HealthValueChanges);
        HealthSamples = new InMemoryHealthSampleRepository(HealthValueChanges);
        Services.AddSingleton<IHealthSampleRepository>(HealthSamples);
        HealthDays = new InMemoryHealthDayRepository(HealthValueChanges);
        Services.AddSingleton<IHealthDayRepository>(HealthDays);

        // Registered first so that AddNeapnoteUi keeps it: the system language must not depend on the test machine.
        Services.AddSingleton(sp => new CultureService(
            sp.GetRequiredService<IAppSettingsService>(), sp.GetRequiredService<IStartupCultureHint>(), CultureInfo.GetCultureInfo("en")));
        Recovery = new FakeStorageRecovery();
        Services.AddSingleton<IStorageRecovery>(Recovery);
        Services.AddSingleton<IScreenAwake>(ScreenAwake);
        Services.AddNeapnoteUi();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    /// <summary>
    /// What components see as <c>RendererInfo</c>: the app's WebView, unless a test takes the DevHost's static
    /// prerendering. Set on the renderer by <see cref="RenderWithRendererInfo{TComponent}"/>, since bUnit has no default.
    /// </summary>
    internal Microsoft.AspNetCore.Components.RendererInfo RendererInfo { get; set; } = new("WebView", true);

    /// <summary>Renders like <c>Render</c>, for components that read <c>RendererInfo</c>; all services must be added.</summary>
    internal IRenderedComponent<TComponent> RenderWithRendererInfo<TComponent>(
        Action<ComponentParameterCollectionBuilder<TComponent>> parameters)
        where TComponent : Microsoft.AspNetCore.Components.IComponent
    {
        Renderer.SetRendererInfo(RendererInfo);
        return Render(parameters);
    }

    internal InMemorySettingsRepository Repository { get; }

    internal FakeClock Clock { get; }

    internal FakeStorageRecovery Recovery { get; }

    /// <summary>Counts the "keep the screen on" requests of every test.</summary>
    internal RecordingScreenAwake ScreenAwake { get; } = new();

    internal InMemoryEntryRepository EntryRepository { get; }

    internal EntryChanges EntryChanges { get; } = new();

    internal HealthValueChanges HealthValueChanges { get; } = new();

    internal InMemoryHealthSampleRepository HealthSamples { get; }

    internal InMemoryHealthDayRepository HealthDays { get; }

    /// <summary>Switches "Use Health Connect" on (off by default).</summary>
    internal Task EnableHealthConnectAsync(bool heart = true) =>
        Services.GetRequiredService<Neapnote.Core.Health.HealthSettingsStore>()
            .SaveAsync(Neapnote.Core.Health.HealthSettings.Defaults with { Enabled = true, HeartEnabled = heart });

    /// <summary>Like <see cref="EnableHealthConnectAsync"/> for tests without <c>async</c>, before the first render.</summary>
    internal void EnableHealthConnect() =>
        Repository.SetAsync(Neapnote.Core.Health.HealthSettingsStore.SettingsKey,
            Neapnote.Core.Health.HealthSettingsStore.SerializeSettings(
                Neapnote.Core.Health.HealthSettings.Defaults with { Enabled = true })).GetAwaiter().GetResult();

    /// <summary>Stores samples and computes their days, like a sync does.</summary>
    internal async Task AddHealthSamplesAsync(params Neapnote.Core.Health.HealthSample[] samples)
    {
        HealthSamples.Samples.AddRange(samples);
        await Services.GetRequiredService<Neapnote.Core.Health.HealthDayStore>()
            .RefreshAsync([.. samples.Select(s => (s.Day, s.Kind)).Distinct()]);
    }

    protected IAppSettingsService Settings => Services.GetRequiredService<IAppSettingsService>();
}
