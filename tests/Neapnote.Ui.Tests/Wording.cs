using System.Text.RegularExpressions;

namespace Neapnote.Ui.Tests;

/// <summary>
/// The wording limits as patterns, shared by all wording tests. The forbidden words are checked per
/// language: every file against the German and English list plus its own (es; bs = Bosnian/Croatian/Serbian in Latin
/// script with the forms of all three and their case endings), since English "reduced" is no Spanish "reduce".
/// </summary>
internal static partial class Wording
{
    // Whole words only: "bewegen" must not trip "wegen", "nimmt" (Android takes the permission back) not "nimm".
    // Causal language, statements about future crashes and instructions.
    private const string ForbiddenDeEn =
        @"diagnos\w*|verursacht\w*|wegen|vorhersage\w*|risiko\w*|reduziere\w*|vermeide\w*|nimm|\w*wahrscheinlich\w*|"
        + @"sollte\w*|solltest|caus(e|es|ed|ing)|risk\w*|predict\w*|avoid\w*|reduce|likely|unlikely|probab\w*|should";

    private const string ForbiddenEs =
        @"diagn[oó]stic\w*|caus[aoó]\w*|debido|culpa|provoca\w*|predic\w*|predec\w*|pron[oó]stic\w*|previsi[oó]n\w*|"
        + @"riesgo\w*|reduc[ei]\w*|reduzc\w*|evit[aeé]\w*|toma|tome|tomes|deber[ií]a\w*|debes|tienes\s+que|hay\s+que|"
        + @"(im)?probab\w*";

    private const string ForbiddenBksWords =
        @"dijagnoz\w*|dijagnost\w*|zbog|zato\s+što|usl(ij)?ed|uzrok\w*|prouzrok\w*|izaziva\w*|izazv\w*|"
        + @"predvi[dđ]\w*|prognoz\w*|predskaz\w*|rizi[kč]\w*|vjerovatn\w*|vjerojatn\w*|verovatn\w*|"
        + @"trebao|trebala|trebalo|trebali|trebale|trebaš|trebate|moraš|morate|"
        + @"smanji\w*|smanjen\w*|izbjegava\w*|izbegava\w*|izbjeg\w*|izbeg\w*|izbje[cć]\w*|izbe[cć]i|uzmi|uzmite";

    [GeneratedRegex(@"\b(" + ForbiddenDeEn + @")\b", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenGermanEnglish();

    [GeneratedRegex(@"\b(" + ForbiddenDeEn + "|" + ForbiddenEs + @")\b", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenSpanish();

    [GeneratedRegex(@"\b(" + ForbiddenDeEn + "|" + ForbiddenBksWords + @")\b", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenBks();

    public static Regex Forbidden(string culture) => culture switch
    {
        "es" => ForbiddenSpanish(),
        "bs" => ForbiddenBks(),
        _ => ForbiddenGermanEnglish(),
    };

    // "What came before?", never "Auslöser".
    [GeneratedRegex(@"\b(ausl[öo]ser\w*|trigger\w*|desencaden\w*|detonante\w*|disparador\w*|okida[čc]\w*)\b", RegexOptions.IgnoreCase)]
    public static partial Regex Trigger();

    // In analysis texts a connection is only ever a possible one. "veza" also means a technical
    // connection in BKS; Health Connect texts say "povezivanje" or "pristup" instead.
    [GeneratedRegex(
        @"\b(zusammenh[äa]ng\w*|connection\w*|association\w*|link(s|ed)?|"
        + @"relaci[oó]n\w*|asociaci[oó]n\w*|v[ií]ncul\w*|conexi[oó]n\w*|correlaci[oó]n\w*|"
        + @"povezanost\w*|vez[aeiou]|vezom|korelacij\w*)\b",
        RegexOptions.IgnoreCase)]
    public static partial Regex Connection();

    [GeneratedRegex(@"\b(m[öo]glich\w*|possible|posibles?|mogu[cć]\w*)\s+$", RegexOptions.IgnoreCase)]
    public static partial Regex PossibleBefore();

    public static bool IsForbidden(string text, string culture) => Forbidden(culture).IsMatch(text) || Trigger().IsMatch(text);

    /// <summary>True if every mention of a connection is directly preceded by "possible".</summary>
    public static bool ConnectionsArePossibleOnly(string text) =>
        Connection().Matches(text).All(m => PossibleBefore().IsMatch(text[..m.Index]));
}
