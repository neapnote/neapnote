using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;

namespace Neapnote.Core.Tests.Backup;

public class BackupMergerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 11, 1);
    private const string FileTag = "c:11111111111111111111111111111111";
    private const string DeviceTag = "c:22222222222222222222222222222222";

    private static Entry E(ModulePayload payload, DateOnly? day = null, int updatedHoursAgo = 1, Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(),
        Day = day ?? Day,
        CreatedUtc = Now.AddDays(-3),
        UpdatedUtc = Now.AddHours(-updatedHoursAgo),
        Payload = payload,
    };

    private static Entry Note(string text, DateOnly? day = null, int updatedHoursAgo = 1, Guid? id = null) =>
        E(new NotePayload { Text = text }, day, updatedHoursAgo, id);

    private static Entry Crash(int startHoursAgo, int? endHoursAgo, int updatedHoursAgo = 1) =>
        E(new CrashPayload
        {
            StartUtc = Now.AddHours(-startHoursAgo),
            EndUtc = endHoursAgo is { } end ? Now.AddHours(-end) : null,
        }, DateOnly.FromDateTime(Now.AddHours(-startHoursAgo).UtcDateTime), updatedHoursAgo);

    private static BackupData File(IEnumerable<Entry> entries, Dictionary<string, string>? settings = null) =>
        new(Now, entries.ToList(), settings ?? [], [], []);

    private static DeviceEntries Device(IEnumerable<Entry>? entries = null, IEnumerable<StoredEntryKey>? unreadable = null,
        bool picture = false) =>
        new((entries ?? []).ToList(), (unreadable ?? []).ToList(), picture);

    private static AppSettings Settings(params CustomTag[] tags) => AppSettings.CreateDefaults() with { CustomTags = tags };

    private static MergePlan Plan(BackupData file, DeviceEntries? device = null, AppSettings? settings = null) =>
        BackupMerger.Plan(file, device ?? Device(), settings ?? Settings());

    [Fact]
    public void Entries_the_device_does_not_have_are_added_unchanged()
    {
        var other = Note("other day", Day.AddDays(-1));
        var plan = Plan(File([other]), Device([Note("device")]));

        Assert.Equal(other, Assert.Single(plan.Entries));
        Assert.Equal(1, plan.Summary.Added);
        Assert.Equal(0, plan.Summary.Skipped);
        Assert.True(plan.DeviceHasData);
        Assert.Empty(plan.Settings);
    }

    [Fact]
    public void The_same_id_keeps_the_device_entry_even_when_the_file_is_newer()
    {
        var id = Guid.NewGuid();
        var plan = Plan(File([Note("file", updatedHoursAgo: 0, id: id)]), Device([Note("device", updatedHoursAgo: 50, id: id)]));

        Assert.Empty(plan.Entries);
        Assert.Equal(1, plan.Summary.AlreadyThere);
    }

    [Fact]
    public void A_one_per_day_module_keeps_the_device_entry_of_the_day()
    {
        var plan = Plan(File([Note("file"), E(new SleepPayload { Quality = 3 })]), Device([Note("device")]));

        var added = Assert.Single(plan.Entries);
        Assert.Equal(ModuleId.Sleep, added.Module);
        Assert.Equal(1, plan.Summary.DayTaken);
    }

    [Fact]
    public void Within_the_file_the_newer_entry_of_a_day_wins()
    {
        var older = Note("older", updatedHoursAgo: 5);
        var newer = Note("newer", updatedHoursAgo: 1);

        var plan = Plan(File([older, newer]));

        Assert.Equal(newer, Assert.Single(plan.Entries));
        Assert.Equal(1, plan.Summary.OlderInFile);
    }

    [Fact]
    public void A_crash_overlapping_a_device_crash_is_skipped_touching_times_are_not_an_overlap()
    {
        var device = Crash(startHoursAgo: 30, endHoursAgo: 20);
        var overlapping = Crash(startHoursAgo: 25, endHoursAgo: 10);
        var touching = Crash(startHoursAgo: 20, endHoursAgo: 15);
        var before = Crash(startHoursAgo: 60, endHoursAgo: 40);

        var plan = Plan(File([overlapping, touching, before]), Device([device]));

        Assert.Equal([before.Id, touching.Id], plan.Entries.Select(e => e.Id));
        Assert.Equal(1, plan.Summary.CrashOverlap);
    }

    [Fact]
    public void A_running_crash_on_the_device_keeps_later_crashes_of_the_file_out()
    {
        var running = Crash(startHoursAgo: 48, endHoursAgo: null);
        var later = Crash(startHoursAgo: 10, endHoursAgo: 5);
        var earlier = Crash(startHoursAgo: 100, endHoursAgo: 90);

        var plan = Plan(File([later, earlier]), Device([running]));

        Assert.Equal(earlier.Id, Assert.Single(plan.Entries).Id);
        Assert.Equal(1, plan.Summary.CrashOverlap);
    }

    [Fact]
    public void A_running_crash_of_the_file_is_skipped_when_the_device_has_a_later_crash()
    {
        var fileRunning = Crash(startHoursAgo: 100, endHoursAgo: null);

        var plan = Plan(File([fileRunning]), Device([Crash(startHoursAgo: 10, endHoursAgo: 5)]));

        Assert.Empty(plan.Entries);
        Assert.Equal(1, plan.Summary.CrashOverlap);
    }

    [Fact]
    public void After_merging_at_most_one_crash_is_running()
    {
        var plan = Plan(File([Crash(startHoursAgo: 5, endHoursAgo: null)]), Device([Crash(startHoursAgo: 50, endHoursAgo: null)]));

        Assert.Empty(plan.Entries);
    }

    [Fact]
    public void Overlapping_crashes_within_the_file_keep_the_newer()
    {
        var older = Crash(startHoursAgo: 30, endHoursAgo: 20, updatedHoursAgo: 9);
        var newer = Crash(startHoursAgo: 25, endHoursAgo: 15, updatedHoursAgo: 2);

        var plan = Plan(File([older, newer]));

        Assert.Equal(newer.Id, Assert.Single(plan.Entries).Id);
        Assert.Equal(1, plan.Summary.OlderInFile);
    }

    [Fact]
    public void Unreadable_device_entries_keep_their_id_and_their_day()
    {
        var sameId = Note("same id", Day.AddDays(-3));
        var unreadable = new[]
        {
            new StoredEntryKey(sameId.Id, Day.AddDays(-10), ModuleId.Energy),
            new StoredEntryKey(Guid.NewGuid(), Day, ModuleId.Note),
        };

        var plan = Plan(File([sameId, Note("same day")]), Device(unreadable: unreadable));

        Assert.Empty(plan.Entries);
        Assert.Equal(2, plan.Summary.Unreadable);
        Assert.True(plan.DeviceHasData);
    }

    [Fact]
    public void An_unreadable_crash_does_not_block_a_crash_of_the_file()
    {
        var crash = Crash(startHoursAgo: 30, endHoursAgo: 20);
        var unreadable = new StoredEntryKey(Guid.NewGuid(), crash.Day, ModuleId.Crash);

        var plan = Plan(File([crash]), Device(unreadable: [unreadable]));

        Assert.Single(plan.Entries);
    }

    [Fact]
    public void A_file_tag_with_the_label_of_a_device_tag_takes_the_device_id()
    {
        var device = new CustomTag(DeviceTag, ModuleId.Symptoms, "items", "Brain fog");
        var file = new CustomTag(FileTag, ModuleId.Symptoms, "items", " brain  FOG ");
        var entry = E(new SymptomsPayload { Items = [new SymptomItem { TagId = FileTag, Intensity = 4 }] });

        var plan = Plan(File([entry], TagSettings(file)), settings: Settings(device));

        var payload = (SymptomsPayload)Assert.Single(plan.Entries).Payload;
        Assert.Equal(DeviceTag, Assert.Single(payload.Items!).TagId);
        Assert.Equal(0, plan.Summary.AddedTags);
        Assert.False(plan.Settings.ContainsKey("app.customTags"));
    }

    [Fact]
    public void A_tag_with_the_same_id_keeps_the_device_label_and_new_tags_are_added()
    {
        var device = new CustomTag(DeviceTag, ModuleId.Symptoms, "items", "Device label", Hidden: true);
        var renamedInFile = device with { Label = "File label", Hidden = false };
        var newTag = new CustomTag(FileTag, ModuleId.Nutrition, "tags", "Oat milk");

        var plan = Plan(File([], TagSettings(renamedInFile, newTag)), settings: Settings(device));

        var tags = AppSettingsService.ParseCustomTags(plan.Settings["app.customTags"])!;
        Assert.Equal([device, newTag], tags);
        Assert.Equal(1, plan.Summary.AddedTags);
    }

    [Fact]
    public void Two_file_tags_with_the_same_label_become_one()
    {
        const string SecondFileTag = "c:33333333333333333333333333333333";
        var first = new CustomTag(FileTag, ModuleId.Symptoms, "items", "Ear noise");
        var second = new CustomTag(SecondFileTag, ModuleId.Symptoms, "items", " ear NOISE");
        var both = E(new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = FileTag, Intensity = 2 }, new SymptomItem { TagId = SecondFileTag, Intensity = 6 }],
        });
        var onlySecond = E(new SymptomsPayload { Items = [new SymptomItem { TagId = SecondFileTag }] }, Day.AddDays(1));

        var plan = Plan(File([both, onlySecond], TagSettings(first, second)));

        Assert.Equal([first], AppSettingsService.ParseCustomTags(plan.Settings["app.customTags"])!);
        Assert.Equal(1, plan.Summary.AddedTags);
        var payloads = plan.Entries.OrderBy(e => e.Day).Select(e => (SymptomsPayload)e.Payload).ToList();
        Assert.Equal([FileTag], payloads[0].Items!.Select(i => i.TagId));
        Assert.Equal([FileTag], payloads[1].Items!.Select(i => i.TagId));
    }

    [Fact]
    public void The_same_label_in_another_field_is_a_different_tag()
    {
        var device = new CustomTag(DeviceTag, ModuleId.Symptoms, "items", "Walk");
        var file = new CustomTag(FileTag, ModuleId.Movement, "activities", "Walk");
        var entry = E(new MovementPayload { Activities = [new ActivityItem { TagId = FileTag }] });

        var plan = Plan(File([entry], TagSettings(file)), settings: Settings(device));

        Assert.Equal(FileTag, ((MovementPayload)Assert.Single(plan.Entries).Payload).Activities![0].TagId);
        Assert.Equal(1, plan.Summary.AddedTags);
    }

    [Fact]
    public void The_picture_of_the_file_is_taken_only_when_the_device_has_none()
    {
        var file = File([], new() { [BackupFormat.WallpaperSettingKey] = "picture" });

        Assert.Equal("picture", Plan(file, Device(picture: false)).Settings[BackupFormat.WallpaperSettingKey]);
        Assert.False(Plan(file, Device(picture: true)).Settings.ContainsKey(BackupFormat.WallpaperSettingKey));
    }

    [Fact]
    public void Preferences_and_modules_of_the_file_are_never_part_of_the_plan()
    {
        var file = File([], new()
        {
            ["app.preferences"] = AppSettingsService.SerializePreferences(AppPreferences.Default with { Culture = "de" }),
            ["app.modules"] = "[]",
        });

        Assert.Empty(Plan(file).Settings);
    }

    [Fact]
    public void Added_entries_of_modules_switched_off_on_the_device_are_counted()
    {
        var settings = AppSettings.CreateDefaults();
        settings = settings with
        {
            Modules = settings.Modules.Select(m => m with { Enabled = m.Module != ModuleId.Sleep }).ToList(),
        };

        var plan = Plan(File([E(new SleepPayload { Quality = 3 }), Note("note")]), settings: settings);

        Assert.Equal(2, plan.Summary.Added);
        Assert.Equal(1, plan.Summary.InDisabledModules);
    }

    [Fact]
    public void An_empty_device_is_reported()
    {
        Assert.False(Plan(File([Note("x")])).DeviceHasData);
    }

    private static Dictionary<string, string> TagSettings(params CustomTag[] tags) =>
        new() { ["app.customTags"] = AppSettingsService.SerializeCustomTags(tags) };
}
