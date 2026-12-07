using System.Text.Json;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.DevTools.Seed;

namespace Neapnote.DevTools.Tests;

public class SeedGeneratorTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 31, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static Dictionary<string, string> TagIds() =>
        SeedTags.Custom.Select((t, i) => (t.Name, Id: "c:" + (i + 1).ToString("x32"))).ToDictionary(x => x.Name, x => x.Id);

    private static SeedPlan Plan(int seed = 1, int days = 120, IReadOnlyList<Func<SeedDay, SeedDay>>? modifiers = null) =>
        SeedGenerator.Generate(new SeedOptions(Now, Berlin, days, seed, modifiers), TagIds());

    private static string Snapshot(SeedPlan plan) =>
        string.Join("\n", plan.Entries.Select(e =>
            $"{e.Id}|{e.Day:O}|{e.CreatedUtc:O}|{JsonSerializer.Serialize(e.Payload, e.Payload.GetType())}"));

    private static DateOnly LocalDay(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Berlin).DateTime);

    [Fact]
    public void The_same_options_give_the_same_plan_and_another_seed_gives_another()
    {
        Assert.Equal(Snapshot(Plan()), Snapshot(Plan()));
        Assert.NotEqual(Snapshot(Plan()), Snapshot(Plan(seed: 2)));
    }

    [Fact]
    public void Every_entry_is_valid_and_not_empty()
    {
        foreach (var entry in Plan().Entries)
        {
            Assert.False(entry.Payload.IsEmpty());
            Assert.Empty(entry.Payload.GetInvalidFields());
        }
    }

    [Fact]
    public void Every_module_is_present()
    {
        var modules = Plan().Entries.Select(e => e.Module).ToHashSet();
        Assert.Equal(Enum.GetValues<ModuleId>().ToHashSet(), modules);
    }

    [Fact]
    public void Nothing_lies_after_now_and_one_entry_per_day_and_module_except_crashes()
    {
        var plan = Plan();
        Assert.All(plan.Entries, e => Assert.True(e.CreatedUtc <= Now));
        Assert.All(plan.Entries.Where(e => e.Module != ModuleId.Crash), e => Assert.True(e.Day <= LocalDay(Now)));
        var duplicates = plan.Entries.Where(e => e.Module != ModuleId.Crash).GroupBy(e => (e.Day, e.Module)).Where(g => g.Count() > 1);
        Assert.Empty(duplicates);
    }

    [Fact]
    public void There_are_whole_days_without_entries_and_a_block_of_missing_days()
    {
        var plan = Plan();
        var today = LocalDay(Now);
        var withEntries = plan.Entries.Where(e => e.Module != ModuleId.Crash).Select(e => e.Day).ToHashSet();
        var missing = Enumerable.Range(0, 120).Select(i => today.AddDays(-i)).Where(d => !withEntries.Contains(d)).ToList();

        Assert.NotEmpty(missing);
        Assert.Contains(missing, d => missing.Contains(d.AddDays(1)) && missing.Contains(d.AddDays(2))
            && missing.Contains(d.AddDays(3)) && missing.Contains(d.AddDays(4)));
    }

    [Fact]
    public void Single_fields_are_missing_in_entries_that_exist()
    {
        var energy = Plan().Entries.Select(e => e.Payload).OfType<EnergyPayload>().ToList();
        var standardOrHigher = energy.Where(p => p.Energy is not null || p.Mood is not null).ToList();

        Assert.Contains(standardOrHigher, p => p.Energy is null);
        Assert.Contains(standardOrHigher, p => p.Mood is null);
    }

    [Fact]
    public void The_detail_level_changes_over_time_and_older_data_stays_minimal()
    {
        var sleeps = Plan().Entries.Where(e => e.Module == ModuleId.Sleep).OrderBy(e => e.Day).ToList();
        var oldest = sleeps.Take(sleeps.Count / 4).Select(e => (SleepPayload)e.Payload).ToList();
        var newest = sleeps.Skip(sleeps.Count * 3 / 4).Select(e => (SleepPayload)e.Payload).ToList();

        Assert.All(oldest, p => Assert.Null(p.DurationMinutes));
        Assert.All(oldest, p => Assert.Null(p.Awakenings));
        Assert.Contains(newest, p => p.DurationMinutes is not null);
        Assert.Contains(newest, p => p.Awakenings is not null);
    }

    [Fact]
    public void Minimal_strengths_are_button_values()
    {
        var plan = Plan();
        var minimal = plan.Entries.Where(e => e.Day < LocalDay(Now).AddDays(-100)).Select(e => e.Payload);
        var strengths = minimal.OfType<SymptomsPayload>().SelectMany(p => p.Items ?? []).Select(i => i.Intensity)
            .Concat(minimal.OfType<PainPayload>().SelectMany(p => p.Regions ?? []).Select(r => r.Intensity))
            .Where(v => v is not null).Select(v => v!.Value).ToList();

        Assert.NotEmpty(strengths);
        Assert.All(strengths, v => Assert.Contains(v, new[] { 3, 6, 9 }));
    }

    [Fact]
    public async Task Crashes_follow_the_crash_rules()
    {
        var plan = Plan();
        var repository = new InMemoryEntryRepository();
        foreach (var crash in plan.Entries.Where(e => e.Module == ModuleId.Crash))
        {
            repository.Entries[crash.Id] = crash;
        }

        var service = new CrashService(repository, new FakeClock(Now, Berlin), new Neapnote.Core.Storage.EntryChanges());
        foreach (var crash in repository.Entries.Values)
        {
            var result = await service.ValidateAsync(crash.Id, CrashService.PayloadOf(crash));
            Assert.Equal(CrashResult.Valid, result.Result);
            Assert.Equal(LocalDay(CrashService.PayloadOf(crash).StartUtc!.Value), crash.Day);
        }
    }

    [Fact]
    public void Crashes_have_all_the_shapes_the_history_has_to_handle()
    {
        var crashes = Plan().Entries.Where(e => e.Module == ModuleId.Crash).Select(CrashService.PayloadOf).ToList();
        var windowStart = LocalDay(Now).AddDays(-89);

        Assert.Contains(crashes, c => c.EndUtc is { } end && LocalDay(end) > LocalDay(c.StartUtc!.Value));
        Assert.Contains(crashes.GroupBy(c => LocalDay(c.StartUtc!.Value)), g => g.Count() >= 2);
        Assert.Contains(crashes, c => c.EndUtc is { } end && TimeZoneInfo.ConvertTime(end, Berlin).TimeOfDay == TimeSpan.Zero);
        Assert.Contains(crashes, c => LocalDay(c.StartUtc!.Value) < windowStart && c.EndUtc is { } end && LocalDay(end) >= windowStart);
        Assert.Single(crashes, c => c.EndUtc is null);
        Assert.Contains(crashes, c => c.Severity is null);
    }

    [Fact]
    public void Own_and_hidden_tags_occur_in_the_older_entries_only()
    {
        var ids = TagIds();
        var plan = Plan();
        var entries = plan.Entries.OrderBy(e => e.Day).ToList();
        var allTagIds = entries.SelectMany(e => e.Payload switch
        {
            SymptomsPayload p => p.Items?.Select(i => i.TagId) ?? [],
            MedicationPayload p => p.Items?.Select(i => i.TagId) ?? [],
            MovementPayload p => p.Activities?.Select(i => i.TagId) ?? [],
            NutritionPayload p => p.Tags ?? [],
            _ => [],
        }).ToHashSet();

        Assert.Contains(ids[SeedTags.Tinnitus], allTagIds);
        Assert.Contains(ids[SeedTags.Yoga], allTagIds);
        Assert.Contains(ids[SeedTags.NightSweats], allTagIds);
        Assert.Contains("soreThroat", allTagIds);
        Assert.Contains("sugar", allTagIds);

        var recent = entries.Where(e => e.Day > LocalDay(Now).AddDays(-40));
        var hidden = new[] { ids[SeedTags.NightSweats], ids[SeedTags.OatMilk], ids[SeedTags.Iron], "soreThroat", "sugar" };
        var recentTags = recent.SelectMany(e => e.Payload switch
        {
            SymptomsPayload p => p.Items?.Select(i => i.TagId) ?? [],
            MedicationPayload p => p.Items?.Select(i => i.TagId) ?? [],
            NutritionPayload p => p.Tags ?? [],
            _ => [],
        });
        Assert.Empty(recentTags.Intersect(hidden));
    }

    [Fact]
    public void Missing_tag_ids_are_refused()
    {
        var ids = TagIds();
        ids.Remove(SeedTags.Yoga);
        Assert.Throws<ArgumentException>(() => SeedGenerator.Generate(new SeedOptions(Now, Berlin), ids));
    }

    [Fact]
    public void Shorter_periods_still_work()
    {
        var plan = Plan(days: 14);
        Assert.NotEmpty(plan.Entries);
        Assert.All(plan.Entries, e => Assert.Empty(e.Payload.GetInvalidFields()));
        Assert.Single(plan.Entries, e => e.Module == ModuleId.Crash);
    }

    [Fact]
    public void Modifiers_change_the_days_without_moving_the_other_values()
    {
        static SeedDay RemoveStrain(SeedDay day) =>
            day with { Payloads = day.Payloads.Where(p => p.Key != ModuleId.Strain).ToDictionary(p => p.Key, p => p.Value) };

        var plain = Plan();
        var modified = Plan(modifiers: [RemoveStrain]);

        Assert.DoesNotContain(modified.Entries, e => e.Module == ModuleId.Strain);
        var others = plain.Entries.Where(e => e.Module != ModuleId.Strain)
            .Select(e => (e.Day, e.Module, Json: JsonSerializer.Serialize(e.Payload, e.Payload.GetType())));
        var othersModified = modified.Entries
            .Select(e => (e.Day, e.Module, Json: JsonSerializer.Serialize(e.Payload, e.Payload.GetType())));
        Assert.Equal(others, othersModified);
    }
}
