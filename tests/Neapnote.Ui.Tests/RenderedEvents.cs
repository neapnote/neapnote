using AngleSharp.Dom;
using Bunit;
using Bunit.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Neapnote.Ui.Tests;

/// <summary>
/// Replaces bUnit's event triggers for code in this namespace. bUnit returns without having run the handler when the
/// renderer is busy, e.g. with the render of an autosave on another thread, so that an assertion right after the event
/// would still read the old markup. These return once the synchronous part of the handler ran; they do not wait for
/// its asynchronous part, which tests may hold back on purpose.
/// </summary>
internal static class RenderedEvents
{
    private const string SavingText = "Saving …";

    public static void Click(this IElement element, MouseEventArgs? args = null)
    {
        var renderer = RendererOf(element);
        EventHandlerDispatchExtensions.Click(element, args!);
        WaitFor(renderer);
    }

    public static void Input<T>(this IElement element, T value)
    {
        var renderer = RendererOf(element);
        EventHandlerDispatchExtensions.Input(element, value);
        WaitFor(renderer);
    }

    public static void Change<T>(this IElement element, T value)
    {
        var renderer = RendererOf(element);
        EventHandlerDispatchExtensions.Change(element, value);
        WaitFor(renderer);
    }

    /// <summary>
    /// Waits for the assertion and for no card showing an unfinished save. The stored value alone does not do: the
    /// render of the finished save is still to come and would replace the elements the next interaction looks up.
    /// </summary>
    public static void WaitForSaved<T>(this IRenderedComponent<T> cut, Action assertion, TimeSpan timeout)
        where T : IComponent =>
        cut.WaitForAssertion(() =>
        {
            assertion();
            Assert.DoesNotContain(cut.FindAll(".card__status"), status => status.TextContent.Contains(SavingText));
        }, timeout);

    // Looked up before the event: the event may remove the element.
    private static BunitRenderer RendererOf(IElement element) => element.Owner!.Context.GetService<BunitRenderer>()!;

    // The renderer works through its queue in order, so the event ran when this empty item comes up.
    private static void WaitFor(BunitRenderer renderer) =>
        renderer.Dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();
}
