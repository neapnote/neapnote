using System.Globalization;
using System.Text;
using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Report;
using static Neapnote.Core.Tests.Report.ReportTestData;

namespace Neapnote.Core.Tests.Report;

public class DailyCsvTests
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CsvHeaders Headers = new("Datum", "Crash-Tag", "Crash-Beginn");

    private static string[] Lines(byte[] bytes)
    {
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes.Take(3));
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.EndsWith("\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        return text[..^2].Split("\r\n");
    }

    private static byte[] Csv(ReportTestData data, DateOnly from, CultureInfo culture, Func<AnalysisFeature, string>? header = null,
        IReadOnlySet<ModuleId>? modules = null)
    {
        var window = data.Window(from, Today);
        var features = DailyCsv.Features(window, [], modules ?? All, heartEnabled: false);
        return DailyCsv.Write(window, features, Headers, header ?? (f => f.Key), Now, TimeZoneInfo.Utc, culture);
    }

    [Fact]
    public void One_row_per_day_with_crash_flags_and_empty_gaps()
    {
        var data = new ReportTestData()
            .Add(D(11, 12), new EnergyPayload { Overall = 3 })
            .Add(D(11, 14), new SleepPayload { DurationMinutes = 470 })
            .Crash(D(11, 10), D(11, 13));

        var lines = Lines(Csv(data, D(11, 12), English));

        var header = lines[0].Split(',');
        Assert.Equal(["Datum", "Crash-Tag", "Crash-Beginn"], header[..3]);
        var overall = Array.IndexOf(header, "energy.overall");
        var sleep = Array.IndexOf(header, "sleep.durationMinutes");
        Assert.Equal(4, lines.Length);
        Assert.Equal(["2026-11-12", "1", "0"], lines[1].Split(',')[..3]); // the crash began before the period
        Assert.Equal("3", lines[1].Split(',')[overall]);
        Assert.Equal("", lines[2].Split(',')[overall]); // no entry: empty, never 0
        Assert.Equal(["2026-11-14", "0", "0"], lines[3].Split(',')[..3]);
        Assert.Equal("470", lines[3].Split(',')[sleep]);
    }

    [Fact]
    public void A_crash_starting_in_the_period_is_marked_on_its_first_day()
    {
        var data = new ReportTestData().Crash(D(11, 13), null);

        var lines = Lines(Csv(data, D(11, 12), English));

        Assert.Equal(["2026-11-13", "1", "1"], lines[2].Split(',')[..3]);
        Assert.Equal(["2026-11-14", "1", "0"], lines[3].Split(',')[..3]);
    }

    [Fact]
    public void A_decimal_comma_gets_a_semicolon_as_separator()
    {
        Assert.Equal(';', DailyCsv.Separator(German));
        Assert.Equal(',', DailyCsv.Separator(English));

        var data = new ReportTestData().Add(D(11, 14), new EnergyPayload { Overall = 3 });
        var lines = Lines(Csv(data, D(11, 14), German));

        Assert.StartsWith("Datum;Crash-Tag;Crash-Beginn;", lines[0]);
        Assert.StartsWith("2026-11-14;0;0;", lines[1]);
    }

    /// <summary>The separator comes from the decimal sign of the culture, not from the language (es-MX writes a point).</summary>
    [Theory]
    [InlineData("es", ';')]
    [InlineData("es-ES", ';')]
    [InlineData("es-MX", ',')]
    [InlineData("bs", ';')]
    [InlineData("hr", ';')]
    [InlineData("sr-Latn", ';')]
    [InlineData("en-GB", ',')]
    public void The_separator_follows_the_decimal_sign(string name, char expected)
    {
        Assert.Equal(expected, DailyCsv.Separator(CultureInfo.GetCultureInfo(name)));
    }

    /// <summary>
    /// A value with decimals (Health Connect litres, rounded to 10 ml): German writes a decimal comma between semicolons,
    /// English a decimal point between commas; the field count stays that of the header.
    /// </summary>
    [Theory]
    [InlineData("de-DE", ';', "1,25")]
    [InlineData("en-US", ',', "1.25")]
    [InlineData("es", ';', "1,25")]
    [InlineData("bs", ';', "1,25")]
    public void A_decimal_value_follows_the_language(string name, char separator, string expected)
    {
        var culture = CultureInfo.GetCultureInfo(name);
        var window = new ReportTestData().Add(D(11, 14), new EnergyPayload { Overall = 3 }).Window(D(11, 14), Today);
        var feature = new FeatureValues(AnalysisVisibility.FeatureOf("hc.hydration")!, [1.25]);

        var lines = Lines(DailyCsv.Write(window, [feature], Headers, f => f.Key, Now, TimeZoneInfo.Utc, culture));

        Assert.Equal(["2026-11-14", "0", "0", expected], lines[1].Split(separator));
        Assert.Equal(lines[0].Split(separator).Length, lines[1].Split(separator).Length);
    }

    [Fact]
    public void Text_cells_are_quoted_and_never_start_a_formula()
    {
        Assert.Equal("Kaffee", DailyCsv.Text("Kaffee", ';'));
        Assert.Equal("\"a;b\"", DailyCsv.Text("a;b", ';'));
        Assert.Equal("a;b", DailyCsv.Text("a;b", ','));
        Assert.Equal("\"Eintrag \"\"X\"\"\"", DailyCsv.Text("Eintrag \"X\"", ','));
        Assert.Equal("'=SUM(A1)", DailyCsv.Text("=SUM(A1)", ','));
        Assert.Equal("'+1", DailyCsv.Text("+1", ','));
        Assert.Equal("'-1", DailyCsv.Text("-1", ','));
        Assert.Equal("'@x", DailyCsv.Text("@x", ','));
        Assert.Equal("\"line\nbreak\"", DailyCsv.Text("line\nbreak", ','));
    }

    [Fact]
    public void Free_text_never_reaches_the_file()
    {
        var data = new ReportTestData()
            .Add(D(11, 14), new NotePayload { Text = "SECRET-NOTE" })
            .Add(D(11, 14), new MedicationPayload { Items = [new MedicationItem { TagId = "mag", DoseNote = "SECRET-DOSE" }] })
            .Crash(D(11, 13), D(11, 13), trigger: "SECRET-TRIGGER");

        var text = Encoding.UTF8.GetString(Csv(data, D(11, 12), English));

        Assert.DoesNotContain("SECRET", text);
    }

    [Fact]
    public void The_columns_are_the_analysis_features_plus_symptom_and_pain_numbers()
    {
        var data = new ReportTestData()
            .Add(D(11, 14), new EnergyPayload { Overall = 3 })
            .Add(D(11, 14), new PainPayload { Regions = [new PainRegion { RegionId = "head", Intensity = 5 }] })
            .Add(D(11, 14), new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue", Intensity = 7 }] });

        var header = Lines(Csv(data, D(11, 14), English))[0].Split(',');

        Assert.Contains("energy.overall", header);
        Assert.Contains("symptoms.max", header);
        Assert.Contains("pain.max", header);
        Assert.Contains("pain.count", header);
        Assert.DoesNotContain(header, h => h.StartsWith("symptoms.items:", StringComparison.Ordinal));
    }

    [Fact]
    public void Modules_outside_the_report_give_no_columns()
    {
        var data = new ReportTestData()
            .Add(D(11, 14), new EnergyPayload { Overall = 3 })
            .Add(D(11, 14), new SleepPayload { Quality = 2 });

        var header = Lines(Csv(data, D(11, 14), English, modules: Without(ModuleId.Sleep)))[0].Split(',');

        Assert.Contains("energy.overall", header);
        Assert.DoesNotContain(header, h => h.StartsWith("sleep.", StringComparison.Ordinal));
    }

    [Fact]
    public void Header_names_from_own_tags_are_guarded()
    {
        var data = new ReportTestData().Add(D(11, 14), new EnergyPayload { Overall = 3 });

        var header = Lines(Csv(data, D(11, 14), English, header: _ => "=cmd|x"))[0];

        Assert.Contains("'=cmd|x", header);
    }
}
