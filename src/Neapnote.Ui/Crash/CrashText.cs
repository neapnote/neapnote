using System.Globalization;
using Microsoft.Extensions.Localization;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Localization;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Crash;

/// <summary>The texts that describe a crash: how long it has run, its row on the Today card and the editor errors.</summary>
public sealed class CrashText(IStringLocalizer<Strings> localizer, IClock clock, CultureService culture)
{
    /// <summary>From this many days on the banner asks whether the crash still runs.</summary>
    public const int StillRunningAfterDays = 7;

    public static bool IsLong(Entry running, DateTimeOffset now) =>
        now - CrashService.PayloadOf(running).StartUtc >= TimeSpan.FromDays(StillRunningAfterDays);

    /// <summary>"Crash running since 14:20", "since yesterday" or "for 3 days" (calendar days).</summary>
    public string Since(Entry running)
    {
        var start = CrashService.PayloadOf(running).StartUtc!.Value;
        var days = clock.Today().DayNumber - clock.ToLocalDay(start).DayNumber;
        return days switch
        {
            <= 0 => localizer["Crash_RunningSince", Time(start)].Value,
            1 => localizer["Crash_RunningSinceYesterday"].Value,
            _ => localizer["Crash_RunningDays", days].Value,
        };
    }

    /// <summary>"08:10–14:30 · moderate", "Mon 22:00 – Tue 06:00" or "since Mon, ongoing".</summary>
    public string Row(Entry crash)
    {
        var payload = CrashService.PayloadOf(crash);
        var start = payload.StartUtc!.Value;
        var today = clock.Today();
        var startDay = clock.ToLocalDay(start);
        var text = payload.EndUtc is not { } end
            ? localizer["Crash_RowRunning", startDay == today ? Time(start) : DayName(startDay, today)].Value
            : clock.ToLocalDay(end) == startDay
                ? $"{Time(start)}–{Time(end)}"
                : $"{DayName(startDay, today)} {Time(start)} – {DayName(clock.ToLocalDay(end), today)} {Time(end)}";

        return payload.Severity is { } severity
            ? localizer["Crash_RowWithSeverity", text, localizer[$"Intensity_{Intensity.ToBand(severity)}"].Value].Value
            : text;
    }

    /// <summary>
    /// A crash with its dates and severity, e.g. "Oct 20 06:00–08:00 · moderate": the row of a list that is not tied to
    /// one day (history), where the time alone would not say which day it was.
    /// </summary>
    public string DatedRow(Entry crash) => CrashService.PayloadOf(crash).Severity is { } severity
        ? localizer["Crash_RowWithSeverity", Describe(crash), localizer[$"Intensity_{Intensity.ToBand(severity)}"].Value].Value
        : Describe(crash);

    /// <summary>A crash with its dates, e.g. "Oct 20 06:00–08:00", to name it in an error message.</summary>
    /// <param name="noBreakInDates">
    /// Each date with its time stays on one line (no-break spaces), the words around it ("since", "ongoing") may still
    /// wrap: the narrow date column of the report.
    /// </param>
    public string Describe(Entry crash, bool noBreakInDates = false)
    {
        string Glue(string text) => noBreakInDates ? text.Replace(' ', '\u00A0') : text;

        var payload = CrashService.PayloadOf(crash);
        var start = payload.StartUtc!.Value;
        var startDay = clock.ToLocalDay(start);
        var from = Glue($"{ShortDate(startDay)} {Time(start)}");
        if (payload.EndUtc is not { } end)
        {
            return localizer["Crash_RowRunning", from].Value;
        }

        var endDay = clock.ToLocalDay(end);
        return endDay == startDay ? $"{from}–{Glue(Time(end))}" : $"{from} – {Glue($"{ShortDate(endDay)} {Time(end)}")}";
    }

    /// <summary>The reason a change was refused; <paramref name="conflict"/> is the crash it collides with.</summary>
    public string Error(CrashResult result, Entry? conflict = null) => localizer[result switch
    {
        CrashResult.EndBeforeStart => "CrashError_EndBeforeStart",
        CrashResult.StartInFuture => "CrashError_StartInFuture",
        CrashResult.EndInFuture => "CrashError_EndInFuture",
        CrashResult.Overlap => "CrashError_Overlap",
        CrashResult.LaterCrashExists => "CrashError_LaterCrashExists",
        CrashResult.AnotherRunning => "CrashError_AnotherRunning",
        CrashResult.NotFound => "CrashError_NotFound",
        CrashResult.StorageFailed => "CrashError_StorageFailed",
        _ => "CrashError_Invalid",
    }, conflict is null ? "" : Describe(conflict)].Value;

    private string ShortDate(DateOnly day)
    {
        var format = culture.Current.DateTimeFormat;
        return day.ToString(format.MonthDayPattern.Replace("MMMM", "MMM"), format);
    }

    private string Time(DateTimeOffset instant) =>
        LocalTime.ToLocal(instant, clock.LocalTimeZone).ToString("t", culture.Current);

    /// <summary>The weekday within the last week, otherwise the short date.</summary>
    private string DayName(DateOnly day, DateOnly today)
    {
        var format = culture.Current.DateTimeFormat;
        var age = today.DayNumber - day.DayNumber;
        return age is >= 0 and < 7
            ? Weekdays.Short(day, culture.Current)
            : day.ToString(format.MonthDayPattern.Replace("MMMM", "MMM"), format);
    }
}
