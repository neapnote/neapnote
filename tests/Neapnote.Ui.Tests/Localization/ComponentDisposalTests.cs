using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Settings;
using Neapnote.Ui.Components;
using Neapnote.Ui.Localization;

namespace Neapnote.Ui.Tests.Localization;

/// <summary>
/// Blazor disposes a component that is <see cref="IAsyncDisposable"/> only through <c>DisposeAsync</c>, so the base
/// class must own that path, or the language and settings handlers stay attached after the component is gone.
/// </summary>
public class ComponentDisposalTests : UiTestContext
{
    private static int Handlers(object service) =>
        (service.GetType().GetField("Changed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(service) as Delegate)
            ?.GetInvocationList().Length ?? 0;

    [Fact]
    public void No_component_implements_async_disposal_on_its_own()
    {
        var components = typeof(NeapnoteComponentBase).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(NeapnoteComponentBase)) && !t.IsAbstract && !t.ContainsGenericParameters);

        var offenders = components
            .Where(t => typeof(IAsyncDisposable).IsAssignableFrom(t))
            .Where(t => t.GetInterfaceMap(typeof(IAsyncDisposable)).TargetMethods.Single().DeclaringType != typeof(NeapnoteComponentBase))
            .Select(t => t.Name)
            .ToList();

        Assert.NotEmpty(components);
        Assert.Empty(offenders);
        Assert.True(typeof(IAsyncDisposable).IsAssignableFrom(typeof(NeapnoteComponentBase)));
    }

    [Fact]
    public async Task A_disposed_component_with_its_own_cleanup_leaves_no_handler_behind()
    {
        var settings = Services.GetRequiredService<IAppSettingsService>();
        var culture = Services.GetRequiredService<CultureService>();
        var before = (Handlers(settings), Handlers(culture));

        Render<DayPickerSheet>(p => p
            .Add(c => c.Day, new DateOnly(2026, 10, 28))
            .Add(c => c.Max, new DateOnly(2026, 10, 28))
            .Add(c => c.OnPicked, EventCallback.Factory.Create<DateOnly>(this, _ => { })));
        Assert.True(Handlers(settings) > before.Item1);

        await DisposeComponentsAsync();

        Assert.Equal(before, (Handlers(settings), Handlers(culture)));
    }
}
