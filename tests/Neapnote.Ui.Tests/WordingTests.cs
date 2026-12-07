using System.Collections;
using System.Globalization;
using System.Resources;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests;

/// <summary>
/// The wording limit holds for every string in every language, not only for the areas that
/// interpret data. A disclaimer does not replace it.
/// </summary>
public class WordingTests
{
    private static readonly ResourceManager Resources = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    /// <summary>
    /// Keys that may use a forbidden word in one language, each with the reason; the pattern itself stays strict
    /// (e.g. es "reduc…", bs "smanjen…" in a text that only describes).
    /// </summary>
    private static readonly IReadOnlyDictionary<(string Culture, string Key), string> Allowed =
        new Dictionary<(string Culture, string Key), string>();

    public static TheoryData<string> Cultures => new(UiCultures.Supported);

    [Theory]
    [MemberData(nameof(Cultures))]
    public void No_string_uses_forbidden_wording(string culture)
    {
        var entries = Entries(culture);

        var offenders = entries
            .Where(e => !Allowed.ContainsKey((culture, e.Key)) && Wording.IsForbidden(e.Value, culture))
            .Select(e => e.Key)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(entries.Count > 500);
        Assert.Empty(offenders);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Analysis_texts_only_speak_of_possible_connections(string culture)
    {
        var offenders = Entries(culture)
            .Where(e => e.Key.StartsWith("Analysis", StringComparison.Ordinal) && !Wording.ConnectionsArePossibleOnly(e.Value))
            .Select(e => e.Key)
            .ToList();

        Assert.Empty(offenders);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Report_texts_only_speak_of_possible_connections(string culture)
    {
        var offenders = Entries(culture)
            .Where(e => e.Key.StartsWith("Report_", StringComparison.Ordinal) && !Wording.ConnectionsArePossibleOnly(e.Value)
                && !DeniesAConnection.Contains(e.Key))
            .Select(e => e.Key)
            .ToList();

        Assert.Empty(offenders);
    }

    /// <summary>
    /// Report keys that name a connection only to deny it ("a comparison, not a hint of a connection"), as the crash
    /// review does in the app.
    /// </summary>
    private static readonly HashSet<string> DeniesAConnection = new(StringComparer.Ordinal) { "Report_ReviewsSelfCheck" };

    /// <summary>
    /// Keys that may name a connection without "possible" (in any language), each with the reason. Everything else in
    /// the app speaks of a connection only as a possible one.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> NotAConnectionClaim = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["HealthAbout_Needs2"] = "en \"connection\" is the technical link between the device app and Health Connect.",
        ["BodySide_Left"] = "de \"Links\" means left, not web links.",
        ["CrashReview_SelfCheck"] = "Names a connection only to deny it: a comparison, not a hint of a connection.",
        ["Report_ReviewsSelfCheck"] = "Names a connection only to deny it, like CrashReview_SelfCheck.",
    };

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Every_text_only_speaks_of_possible_connections(string culture)
    {
        var offenders = Entries(culture)
            .Where(e => !NotAConnectionClaim.ContainsKey(e.Key) && !Wording.ConnectionsArePossibleOnly(e.Value))
            .Select(e => e.Key)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Every_connection_exception_is_still_needed_and_names_a_reason()
    {
        Assert.All(NotAConnectionClaim, exception =>
        {
            Assert.False(string.IsNullOrWhiteSpace(exception.Value));
            Assert.Contains(UiCultures.Supported, c => !Wording.ConnectionsArePossibleOnly(Entries(c)[exception.Key]));
        });
    }

    /// <summary>Texts of the crash review that the report prints as they are (<c>CrashReviewView</c>).</summary>
    private static readonly HashSet<string> PrintedInReport = new(StringComparer.Ordinal)
    {
        "CrashReview_TooFewDays", "CrashReview_New", "CrashReview_OnlyCrashDays", "CrashReview_Basis", "CrashReview_AllHidden",
        "CrashReview_DateRange", "CrashReview_NumberValue", "CrashReview_YesNoValue", "CrashReview_YesNoValueActivity",
        "CrashReview_YesNoValueNutrition", "CrashReview_YesNoValueMedication",
    };

    /// <summary>The report is read by the doctor: first person or neutral, never "you".</summary>
    [Theory]
    [InlineData("en", @"\b(you|your|yours|yourself)\b")]
    [InlineData("de", @"\b(du|dein\w*|dir|dich)\b")]
    [InlineData("es", @"\b(tú|tu|tus|te|ti|contigo|usted\w*)\b")]
    [InlineData("bs", @"\b(ti|tebe|tebi|tvoj\w*|vi|vas|vam|vama|vaš\w*)\b")]
    public void Report_texts_never_address_the_reader(string culture, string pattern)
    {
        var offenders = Entries(culture)
            .Where(e => (e.Key.StartsWith("Report_", StringComparison.Ordinal) || PrintedInReport.Contains(e.Key))
                && System.Text.RegularExpressions.Regex.IsMatch(e.Value, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Select(e => e.Key)
            .ToList();

        Assert.Contains(Entries(culture).Keys, k => k.StartsWith("Report_", StringComparison.Ordinal));
        Assert.Empty(offenders);
    }

    /// <summary>The statistics documents follow the same wording limits, each by its own language; no exceptions.</summary>
    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    public void Statistics_documents_keep_the_wording_limits(string culture)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent ?? throw new FileNotFoundException("Neapnote.slnx");
        }

        var lines = File.ReadAllLines(Path.Combine(dir.FullName, "docs", $"STATISTICS.{culture}.md"));

        Assert.True(lines.Length > 100);
        Assert.DoesNotContain(lines, l => Wording.IsForbidden(l, culture) || !Wording.ConnectionsArePossibleOnly(l));
    }

    /// <summary>The encryption explanations follow the same wording limits, each by its own language; no exceptions.</summary>
    [Theory]
    [InlineData("SECURITY.de.md", "de")]
    [InlineData("SECURITY.en.md", "en")]
    public void Security_documents_keep_the_wording_limits(string file, string culture)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent ?? throw new FileNotFoundException("Neapnote.slnx");
        }

        var lines = File.ReadAllLines(Path.Combine(dir.FullName, "docs", file));

        Assert.True(lines.Length > 50);
        Assert.DoesNotContain(lines, l => Wording.IsForbidden(l, culture) || !Wording.ConnectionsArePossibleOnly(l));
    }

    /// <summary>The README and the issue template are public English texts and follow the same limits; no exceptions.</summary>
    [Theory]
    [InlineData("README.md")]
    [InlineData(".github/ISSUE_TEMPLATE/issue.md")]
    public void Public_texts_keep_the_wording_limits(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent ?? throw new FileNotFoundException("Neapnote.slnx");
        }

        var lines = File.ReadAllLines(Path.Combine(dir.FullName, file));

        Assert.True(lines.Length > 10);
        Assert.DoesNotContain(lines, l => Wording.IsForbidden(l, "en") || !Wording.ConnectionsArePossibleOnly(l));
    }

    [Fact]
    public void Allowed_keys_exist_and_name_a_reason()
    {
        Assert.All(Allowed, a =>
        {
            Assert.Contains(a.Key.Culture, UiCultures.Supported);
            Assert.True(Wording.IsForbidden(Entries(a.Key.Culture)[a.Key.Key], a.Key.Culture), $"{a.Key} no longer needs the exception");
            Assert.False(string.IsNullOrWhiteSpace(a.Value));
        });
    }

    [Theory]
    [InlineData("de", "Sich bewegen ist erlaubt.", false)]
    [InlineData("de", "Android nimmt die Erlaubnis zurück.", false)]
    [InlineData("de", "This happens because of the weather.", false)]
    [InlineData("de", "Das passiert wegen des Wetters.", true)]
    [InlineData("de", "Nimm eine Pause.", true)]
    [InlineData("de", "Ein Crash ist dann wahrscheinlicher.", true)]
    [InlineData("de", "Das ist unwahrscheinlich.", true)]
    [InlineData("de", "Du solltest mehr schlafen.", true)]
    [InlineData("de", "A crash is likely.", true)]
    [InlineData("de", "You should rest.", true)]
    [InlineData("de", "Sleep may cause this.", true)]
    [InlineData("de", "Auslöser ist der Kaffee.", true)]
    [InlineData("de", "A trigger for the crash.", true)]
    [InlineData("es", "Esto pasa debido al tiempo.", true)]
    [InlineData("es", "El sueño causa el crash.", true)]
    [InlineData("es", "Un crash es más probable.", true)]
    [InlineData("es", "Deberías dormir más.", true)]
    [InlineData("es", "Evita el café.", true)]
    [InlineData("es", "Reduce el esfuerzo.", true)]
    [InlineData("es", "Toma una pausa.", true)]
    [InlineData("es", "Tienes que descansar.", true)]
    [InlineData("es", "El riesgo de un crash.", true)]
    [InlineData("es", "Un desencadenante del crash.", true)]
    [InlineData("es", "Antes de 4 de 6 crashes hubo poco sueño.", false)]
    [InlineData("es", "Medicación tomada a las 8.", false)]
    [InlineData("bs", "To se dešava zbog vremena.", true)]
    [InlineData("bs", "Umoran sam zato što nisam spavao.", true)]
    [InlineData("bs", "San uzrokuje crash.", true)]
    [InlineData("bs", "Crash je vjerovatniji.", true)]
    [InlineData("bs", "Crash je vjerojatniji.", true)]
    [InlineData("bs", "Crash je verovatniji.", true)]
    [InlineData("bs", "Trebao bi više spavati.", true)]
    [InlineData("bs", "Moraš se odmoriti.", true)]
    [InlineData("bs", "Smanji napor.", true)]
    [InlineData("bs", "Izbjegavaj kafu.", true)]
    [InlineData("bs", "Izbegavaj kafu.", true)]
    [InlineData("bs", "Uzmi pauzu.", true)]
    [InlineData("bs", "Rizik od crasha.", true)]
    [InlineData("bs", "Okidač za crash.", true)]
    [InlineData("bs", "Prije 4 od 6 crasheva bilo je malo sna.", false)]
    [InlineData("bs", "Za napomene je potrebno 10 unosa.", false)]
    [InlineData("en", "The picture is stored at a reduced size.", false)]
    public void The_check_matches_whole_words(string culture, string text, bool expected)
    {
        Assert.Equal(expected, Wording.IsForbidden(text, culture));
    }

    [Theory]
    [InlineData("Möglicher Zusammenhang: Schlaf", true)]
    [InlineData("Possible connection: sleep", true)]
    [InlineData("Ein Zusammenhang mit Schlaf", false)]
    [InlineData("A link to sleep", false)]
    [InlineData("Nach Tagen mit wenig Schlaf", true)]
    [InlineData("Posible relación: sueño", true)]
    [InlineData("Una relación con el sueño", false)]
    [InlineData("Moguća povezanost: san", true)]
    [InlineData("Moguće povezanosti sa snom", true)]
    [InlineData("Povezanost sa snom", false)]
    [InlineData("Veza sa snom", false)]
    [InlineData("Povezivanje s Health Connectom je uključeno.", true)]
    [InlineData("Pristup za Health Connect je uključen.", true)]
    public void Connections_must_be_possible_ones(string text, bool expected)
    {
        Assert.Equal(expected, Wording.ConnectionsArePossibleOnly(text));
    }

    /// <summary>Only the values of this culture's file, without falling back to the default.</summary>
    private static Dictionary<string, string> Entries(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);
        return Resources.GetResourceSet(info, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? "", StringComparer.Ordinal);
    }
}
