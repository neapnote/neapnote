using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Ui.Backup;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Tests.Backup;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>Health values in the restore flow: counted in days, calm wording, nothing technical.</summary>
public class RestoreHealthTests : UiTestContext
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly DateOnly Day = new(2026, 10, 27);
    private const string Passphrase = "correct horse battery";

    private readonly FakeBackupService _backup = new();
    private readonly FakeFileShare _files = new() { ToPick = ("2026-10-01.neapbak", [9, 8, 7, 6]) };

    public RestoreHealthTests()
    {
        _backup.Target = EntryRepository;
        Services.AddSingleton<IBackupService>(_backup);
        Services.AddSingleton<IFileShareService>(_files);
        Services.AddSingleton<IHapticsService>(new RecordingHaptics());
    }

    private static HealthSample Steps(DateOnly day) => FakeHealthSource.Steps(FakeHealthSource.Watch, day);

    private BackupData File(int rawDays = 0, int dayValues = 0, bool settings = false)
    {
        var values = new Dictionary<string, string>();
        if (settings)
        {
            values[HealthSettingsStore.SettingsKey] = HealthSettingsStore.SerializeSettings(HealthSettings.Defaults);
        }

        return new BackupData(Clock.UtcNow, [Entry.Create(Day, new NotePayload { Text = "a" }, Clock)], values,
            [.. Enumerable.Range(0, rawDays).Select(i => Steps(Day.AddDays(-i)))],
            [.. Enumerable.Range(0, dayValues).Select(i => new HealthDay(Day.AddYears(-1).AddDays(-i)) { Steps = new HealthValue(1, "x") })]);
    }

    private static DeviceHealth DeviceWithValues() => new(new HashSet<string> { "id" },
        [], new Dictionary<DateOnly, HealthDay>(), new HashSet<DateOnly>());

    private async Task<IRenderedComponent<RestorePage>> PreviewAsync(BackupData data)
    {
        _backup.Opened = data;
        await Settings.EnsureLoadedAsync();
        Services.GetRequiredService<NavigationManager>().NavigateTo("restore");
        var cut = Render<RestorePage>();
        cut.Find(".restore-pick").Click();
        cut.WaitForAssertion(() => cut.Find("#restore-pass"), Timeout);
        cut.Find("#restore-pass").Input(Passphrase);
        cut.Find(".restore-open").Click();
        cut.WaitForAssertion(() => cut.Find(".restore-preview"), Timeout);
        return cut;
    }

    private static IElement? HealthLine(IRenderedComponent<RestorePage> cut) => cut.FindAll(".restore-health").SingleOrDefault();

    [Fact]
    public async Task The_preview_counts_days_with_health_values()
    {
        var cut = await PreviewAsync(File(rawDays: 3, dayValues: 400));

        Assert.Equal("Values from Health Connect: 403 days", HealthLine(cut)?.TextContent);
    }

    [Fact]
    public async Task Without_health_values_the_preview_has_no_health_line()
    {
        var cut = await PreviewAsync(File(settings: true));

        Assert.Null(HealthLine(cut));
    }

    [Fact]
    public async Task A_file_with_values_names_them_in_the_explanation_and_the_confirmation()
    {
        var cut = await PreviewAsync(File(rawDays: 1, settings: true));

        cut.Find(".restore-replace").Click();
        Assert.Contains("values from Health Connect", cut.Find(".restore-confirm").TextContent);
        cut.Find(".restore-continue").Click();

        Assert.Equal("The Health Connect settings come from the backup. The next sync adds the values from Health Connect.",
            HealthLine(cut)?.TextContent);
    }

    [Fact]
    public async Task Settings_without_values_say_that_the_device_values_go()
    {
        _backup.DeviceHealth = DeviceWithValues();
        var cut = await PreviewAsync(File(settings: true));

        cut.Find(".restore-replace").Click();
        Assert.Contains("values from Health Connect", cut.Find(".restore-confirm").TextContent);
        cut.Find(".restore-continue").Click();

        Assert.StartsWith("The backup contains no values from Health Connect.", HealthLine(cut)?.TextContent);
    }

    [Fact]
    public async Task A_file_that_says_nothing_about_health_says_nothing_about_it()
    {
        _backup.DeviceHealth = DeviceWithValues();
        var cut = await PreviewAsync(File());

        cut.Find(".restore-replace").Click();
        Assert.DoesNotContain("Health Connect", cut.Find(".restore-confirm").TextContent);
        cut.Find(".restore-continue").Click();

        Assert.Null(HealthLine(cut));
    }

    [Fact]
    public async Task A_device_with_only_health_values_can_merge_and_sees_the_new_days()
    {
        _backup.DeviceHealth = DeviceWithValues();
        var cut = await PreviewAsync(File(rawDays: 2));

        cut.Find(".restore-merge").Click();

        Assert.Equal("Values from Health Connect: new on 2 days", HealthLine(cut)?.TextContent);
    }

    [Fact]
    public async Task Only_new_health_days_do_not_count_as_nothing_to_add()
    {
        // Found in the DevHost run: "nothing missing" next to "new on 4 days".
        var file = File(rawDays: 2);
        _backup.DeviceHealth = DeviceWithValues();
        foreach (var entry in file.Entries)
        {
            EntryRepository.Entries[entry.Id] = entry;
        }

        var cut = await PreviewAsync(file);
        cut.Find(".restore-merge").Click();

        var overview = cut.Find(".restore-merge-confirm").TextContent;
        Assert.DoesNotContain("holds nothing that is missing", overview);
        Assert.DoesNotContain("New entries", overview);
        Assert.Contains("new on 2 days", overview);
    }

    [Fact]
    public async Task Not_enough_room_names_about_how_many_megabytes_to_free()
    {
        _backup.ReplaceFailure = new BackupException(BackupFailure.NotEnoughSpace) { MissingBytes = 179_400_000 };
        var cut = await PreviewAsync(File(rawDays: 1));

        cut.Find(".restore-replace").Click();
        cut.Find(".restore-continue").Click();
        cut.Find(".restore-confirm-replace").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "There is not enough free storage on the phone. Nothing was changed. Free about 180 MB and try again.",
            cut.Find(".restore-error").TextContent), Timeout);
    }

    [Fact]
    public void Today_names_the_health_days_of_a_restore()
    {
        Services.GetRequiredService<RestoreNotice>().Set(new RestoreResult(12, 3, HealthDays: 412));

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.StartsWith("Backup restored. Entries: 12, values from Health Connect: 412 days.",
            cut.Find(".restore-notice").TextContent.Trim()), Timeout);
    }

    [Fact]
    public void Today_names_the_new_health_days_of_a_merge()
    {
        Services.GetRequiredService<RestoreNotice>().Set(new MergeSummary(5, 1, 0, 0, 0, 0, 0, 0) { HealthDaysAdded = 37 });

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.StartsWith(
            "Backup merged. New entries: 5, left out: 1, values from Health Connect: new on 37 days.",
            cut.Find(".restore-notice").TextContent.Trim()), Timeout);
    }

    [Fact]
    public void Without_health_values_the_notice_stays_as_before()
    {
        Services.GetRequiredService<RestoreNotice>().Set(new RestoreResult(12, 3));

        var cut = Render<Home>();

        cut.WaitForAssertion(() => Assert.Equal("Backup restored. Entries: 12.", cut.Find(".restore-notice").TextContent.Trim()), Timeout);
        Assert.Empty(cut.FindAll(".restore-notice__wait"));
    }

    [Fact]
    public async Task The_backup_page_names_the_health_values_only_when_there_are_some()
    {
        var without = Render<BackupPage>();
        Assert.Empty(without.FindAll(".backup-health-note"));

        await AddHealthSamplesAsync(Steps(Day));
        var with = Render<BackupPage>();

        with.WaitForAssertion(() => Assert.Contains("single measurements of the last 12 months",
            with.Find(".backup-health-note").TextContent), Timeout);
    }
}
