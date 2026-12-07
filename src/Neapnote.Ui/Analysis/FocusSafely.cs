using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Neapnote.Ui.Analysis;

/// <summary>
/// Moving the focus is a courtesy: when the element is already gone again (a quick second tap, a new render), the
/// browser refuses and nothing else may break. An unhandled JS error would end the whole circuit.
/// </summary>
internal static class FocusSafely
{
    public static async Task FocusAsync(ElementReference element)
    {
        try
        {
            await element.FocusAsync();
        }
        catch (JSException)
        {
        }
    }
}
