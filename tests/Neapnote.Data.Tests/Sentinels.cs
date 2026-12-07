using Neapnote.Core.Entries;
using Neapnote.Core.Platform;

namespace Neapnote.Data.Tests;

/// <summary>
/// Distinctive health data that must never show up in plain text on disk or in logs.
/// </summary>
internal static class Sentinels
{
    public const string NoteText = "SENTINEL-NOTE-3c9e1f";
    public const string DoseNote = "SENTINEL-DOSE-8a27d4";
    public const string Trigger = "SENTINEL-TRIGGER-51b0aa";
    public const string SettingValue = "SENTINEL-SETTING-e4d913";

    /// <summary>An unusual day, so that it can be searched for in logs.</summary>
    public static readonly DateOnly Day = new(1999, 12, 31);

    public static IReadOnlyList<string> All => [NoteText, DoseNote, Trigger, SettingValue];

    public static IReadOnlyList<Entry> Entries(IClock clock) =>
    [
        Entry.Create(Day, new NotePayload { Text = NoteText }, clock),
        Entry.Create(Day, new MedicationPayload
        {
            Items = [new MedicationItem { TagId = "c:0123456789abcdef0123456789abcdef", DoseNote = DoseNote }],
        }, clock),
        Entry.Create(Day, new CrashPayload
        {
            StartUtc = clock.UtcNow.AddHours(-3),
            Severity = 8,
            SuspectedTrigger = Trigger,
        }, clock),
    ];
}
