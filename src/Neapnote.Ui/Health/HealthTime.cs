using System.Globalization;
using Microsoft.Extensions.Localization;
using Neapnote.Core.Platform;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Health;

/// <summary>"today, 08:12", "yesterday, 21:40" or the short date with the time, in the device's zone and the chosen language.</summary>
internal static class HealthTime
{
    public static string Describe(DateTimeOffset utc, IClock clock, IStringLocalizer<Strings> l, CultureInfo culture)
    {
        var local = TimeZoneInfo.ConvertTime(utc, clock.LocalTimeZone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.UtcNow, clock.LocalTimeZone).DateTime);
        var day = DateOnly.FromDateTime(local.DateTime);
        var time = local.ToString("t", culture);
        return day == today ? l["Health_TodayAt", time]
            : day == today.AddDays(-1) ? l["Health_YesterdayAt", time]
            : l["Health_DateAt", local.ToString("d", culture), time];
    }
}
