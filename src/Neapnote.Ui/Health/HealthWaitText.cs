using Microsoft.Extensions.Localization;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Health;

/// <summary>
/// The words of a wait for Health Connect values, the same on every page: reading or preparing, and after a longer
/// wait that it can take a while (a first import takes 30–40 s on the test device).
/// </summary>
public static class HealthWaitText
{
    /// <summary>After this long a run is called long; a usual sync takes 1–2 s.</summary>
    public static readonly TimeSpan LongAfter = TimeSpan.FromSeconds(5);

    public static string For(IStringLocalizer<Strings> l, bool preparing, bool takingLong)
    {
        var text = l[preparing ? "Health_Preparing" : "Health_Reading"].Value;
        return takingLong ? $"{text} {l["Health_TakesAWhile"].Value}" : text;
    }
}
