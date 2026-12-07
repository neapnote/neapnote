using System.Globalization;
using System.Text;
using Neapnote.Core.Analysis;
using Neapnote.Core.Health;
using Neapnote.Core.History;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Report;

/// <summary>The fixed first columns of the CSV, in the language of the app.</summary>
public sealed record CsvHeaders(string Date, string CrashDay, string CrashStart);

/// <summary>
/// The CSV export of the daily features: one row per day of the period (also days without an entry, then
/// empty), oldest first; date, crash day and crash beginning (1/0), then the features of the analysis in feature order
/// (numbers, yes/no as 1/0, unknown empty), Health Connect values rounded as the analysis rounds them, and the
/// strongest symptom, the strongest pain and the number of painful regions. Never free text. UTF-8 with BOM, CRLF,
/// fields quoted after RFC 4180. A language with a decimal comma gets ";" as separator, otherwise ",".
/// </summary>
public static class DailyCsv
{
    /// <summary>The review numbers that go into the CSV; the yes/no per symptom stays out (that is the symptom list).</summary>
    private static readonly IReadOnlySet<string> ReviewColumns = FeatureExtractor.ReviewNumberKeys.ToHashSet(StringComparer.Ordinal);

    /// <summary>The feature columns of the period for the chosen modules.</summary>
    public static IReadOnlyList<FeatureValues> Features(HistoryWindow window, IReadOnlyList<HealthDay> healthDays,
        IReadOnlySet<ModuleId> modules, bool heartEnabled)
    {
        var days = window.To.DayNumber - window.From.DayNumber + 1;
        var features = FeatureExtractor.Extract(window.From, days, window.Entries, healthDays, modules, heartEnabled);
        var recorded = new bool[days];
        foreach (var (_, list) in FeatureExtractor.LatestPerDay(window.From, days, window.Entries, modules))
        {
            foreach (var (index, _) in list)
            {
                recorded[index] = true;
            }
        }

        var review = FeatureExtractor.ExtractReview(window.From, days, window.Entries, modules, recorded)
            .Where(f => ReviewColumns.Contains(f.Feature.Key));
        return [.. features.Concat(review)];
    }

    /// <summary>The CSV as bytes, ready to go into the chosen document.</summary>
    /// <param name="header">The column name of a feature, in the language of the app (may contain names of own tags).</param>
    public static byte[] Write(HistoryWindow window, IReadOnlyList<FeatureValues> features, CsvHeaders headers,
        Func<AnalysisFeature, string> header, DateTimeOffset now, TimeZoneInfo zone, CultureInfo culture)
    {
        var days = window.To.DayNumber - window.From.DayNumber + 1;
        var crashDay = new bool[days];
        var crashStart = new bool[days];
        foreach (var span in window.SpansIn(window.From, window.To, now, zone).Select(c => c.Span))
        {
            for (var day = span.FirstDay; day <= span.LastDay; day = day.AddDays(1))
            {
                var index = day.DayNumber - window.From.DayNumber;
                if (index >= 0 && index < days)
                {
                    crashDay[index] = true;
                    crashStart[index] |= day == span.FirstDay;
                }
            }
        }

        var separator = Separator(culture);
        var text = new StringBuilder();
        AppendRow(text, separator,
            [Text(headers.Date, separator), Text(headers.CrashDay, separator), Text(headers.CrashStart, separator),
                .. features.Select(f => Text(header(f.Feature), separator))]);
        for (var i = 0; i < days; i++)
        {
            AppendRow(text, separator,
            [
                window.From.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                crashDay[i] ? "1" : "0",
                crashStart[i] ? "1" : "0",
                .. features.Select(f => f.Values[i] is { } v ? v.ToString("0.##", culture) : ""),
            ]);
        }

        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(text.ToString());
        return [.. preamble, .. body];
    }

    /// <summary>";" where the decimal separator is a comma (spreadsheets read the file that way), "," otherwise.</summary>
    public static char Separator(CultureInfo culture) => culture.NumberFormat.NumberDecimalSeparator == "," ? ';' : ',';

    /// <summary>
    /// A text cell: a leading = + - @ tab or carriage return gets a "'" so spreadsheets never read it as a formula (only
    /// names of own tags can start like that); quoted when it holds the separator, a quote or a line break.
    /// </summary>
    internal static string Text(string value, char separator)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.IndexOfAny([separator, '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static void AppendRow(StringBuilder text, char separator, IEnumerable<string> cells)
    {
        text.AppendJoin(separator, cells);
        text.Append("\r\n");
    }
}
