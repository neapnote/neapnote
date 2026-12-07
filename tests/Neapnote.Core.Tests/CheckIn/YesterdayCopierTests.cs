using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.CheckIn;

public class YesterdayCopierTests
{
    private static readonly DateOnly Day = new(2026, 10, 5);

    private readonly EntryChanges _changes = new();
    private readonly InMemoryEntryRepository _repository;
    private readonly ModuleEntryService _entries;
    private readonly FakeSettingsRepository _settingsRepository = new();
    private readonly AppSettingsService _settings;
    private readonly YesterdayCopier _copier;

    public YesterdayCopierTests()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 10, 5, 8, 0, 0, TimeSpan.Zero));
        _repository = new InMemoryEntryRepository(_changes);
        _entries = new ModuleEntryService(_repository, clock, _changes);
        _settings = new AppSettingsService(_settingsRepository, clock);
        _copier = new YesterdayCopier(_entries, _settings, clock);
    }

    [Fact]
    public async Task A_note_is_never_copied()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new NotePayload { Text = "x" });

        Assert.False(YesterdayCopier.IsSupported(ModuleId.Note));
        Assert.Equal(CopyStatus.NotSupported, (await _copier.CopyAsync(Day, ModuleId.Note)).Status);
    }

    [Fact]
    public async Task The_last_meal_moves_to_the_same_local_time_of_the_day()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new NutritionPayload
        {
            LastMealUtc = new DateTimeOffset(2026, 10, 4, 6, 30, 0, TimeSpan.Zero),
        });

        var result = await _copier.CopyAsync(Day, ModuleId.Nutrition);

        Assert.Equal(new DateTimeOffset(2026, 10, 5, 6, 30, 0, TimeSpan.Zero), ((NutritionPayload)result.Payload!).LastMealUtc);
    }

    [Fact]
    public async Task A_last_meal_that_would_lie_in_the_future_is_dropped()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new NutritionPayload
        {
            MealCount = 3,
            LastMealUtc = new DateTimeOffset(2026, 10, 4, 20, 0, 0, TimeSpan.Zero),
        });

        var result = await _copier.CopyAsync(Day, ModuleId.Nutrition);

        var copied = (NutritionPayload)result.Payload!;
        Assert.Equal(3, copied.MealCount);
        Assert.Null(copied.LastMealUtc);
    }

    [Fact]
    public async Task Copies_into_an_empty_card_as_a_new_entry_for_the_day()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new StrainPayload { Overall = 7 });

        var result = await _copier.CopyAsync(Day, ModuleId.Strain);

        Assert.Equal(CopyStatus.Copied, result.Status);
        Assert.Equal(7, ((StrainPayload)result.Payload!).Overall);
        var today = await _entries.GetAsync(Day, ModuleId.Strain);
        Assert.Equal(7, ((StrainPayload)today!.Payload).Overall);
        Assert.Equal(2, _repository.Entries.Count);
        Assert.NotEqual((await _entries.GetAsync(Day.AddDays(-1), ModuleId.Strain))!.Id, today.Id);
    }

    [Fact]
    public async Task Never_overwrites_existing_values()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new EnergyPayload { Overall = 5 });
        await _entries.SaveAsync(Day, new EnergyPayload { Overall = 1 });

        var result = await _copier.CopyAsync(Day, ModuleId.Energy);

        Assert.Equal(CopyStatus.TargetNotEmpty, result.Status);
        Assert.False(await _copier.CanCopyAsync(Day, ModuleId.Energy));
        Assert.Equal(1, ((EnergyPayload)(await _entries.GetAsync(Day, ModuleId.Energy))!.Payload).Overall);
    }

    [Fact]
    public async Task Without_an_entry_the_day_before_there_is_nothing_to_copy()
    {
        await _entries.SaveAsync(Day.AddDays(-2), new EnergyPayload { Overall = 5 });

        var result = await _copier.CopyAsync(Day, ModuleId.Energy);

        Assert.Equal(CopyStatus.NothingToCopy, result.Status);
        Assert.False(await _copier.CanCopyAsync(Day, ModuleId.Energy));
        Assert.Single(_repository.Entries);
    }

    [Fact]
    public async Task Sleep_is_copied_like_any_other_module()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new SleepPayload { Quality = 4 });

        var result = await _copier.CopyAsync(Day, ModuleId.Sleep);

        Assert.Equal(CopyStatus.Copied, result.Status);
        Assert.Equal(4, ((SleepPayload)(await _entries.GetAsync(Day, ModuleId.Sleep))!.Payload).Quality);
    }

    [Fact]
    public async Task A_module_with_several_entries_per_day_is_not_supported()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new EnergyPayload { Overall = 4 });

        Assert.False(YesterdayCopier.IsSupported(ModuleId.Crash));
        Assert.Equal(CopyStatus.NotSupported, (await _copier.CopyAsync(Day, ModuleId.Crash)).Status);
    }

    [Fact]
    public async Task The_source_is_reported_even_when_the_card_has_values()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new EnergyPayload { Overall = 5 });
        await _entries.SaveAsync(Day, new EnergyPayload { Overall = 1 });

        Assert.True(await _copier.HasSourceAsync(Day, ModuleId.Energy));
        Assert.False(await _copier.CanCopyAsync(Day, ModuleId.Energy));
        Assert.False(await _copier.HasSourceAsync(Day, ModuleId.Strain));
    }

    [Fact]
    public async Task Symptoms_with_custom_tags_are_copied_as_they_are()
    {
        var payload = new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = "c:0123456789abcdef0123456789abcdef", Intensity = 6 }],
        };
        await _entries.SaveAsync(Day.AddDays(-1), payload);

        var result = await _copier.CopyAsync(Day, ModuleId.Symptoms);

        Assert.Equal(payload, result.Payload);
    }

    [Fact]
    public async Task Hidden_symptoms_are_left_out_together_with_their_intensity()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = "brainFog", Intensity = 8 }, new SymptomItem { TagId = "fatigue", Intensity = 3 }],
        });
        await _settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        var result = await _copier.CopyAsync(Day, ModuleId.Symptoms);

        var item = Assert.Single(((SymptomsPayload)result.Payload!).Items!);
        Assert.Equal("fatigue", item.TagId);
        Assert.Equal(3, item.Intensity);
        var saved = (SymptomsPayload)(await _entries.GetAsync(Day, ModuleId.Symptoms))!.Payload;
        Assert.Equal("fatigue", Assert.Single(saved.Items!).TagId);
    }

    [Fact]
    public async Task Hidden_custom_tags_are_left_out_too()
    {
        var tag = (await _settings.AddCustomTagAsync(ModuleId.Symptoms, "items", "Ohrensausen", [])).Tag!;
        await _entries.SaveAsync(Day.AddDays(-1), new SymptomsPayload
        {
            Items = [new SymptomItem { TagId = tag.Id, Intensity = 6 }, new SymptomItem { TagId = "fatigue" }],
        });
        await _settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", tag.Id, true);

        var result = await _copier.CopyAsync(Day, ModuleId.Symptoms);

        Assert.Equal("fatigue", Assert.Single(((SymptomsPayload)result.Payload!).Items!).TagId);
    }

    [Fact]
    public async Task Nothing_to_copy_when_only_hidden_tags_remain()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new SymptomsPayload { Items = [new SymptomItem { TagId = "brainFog" }] });
        await _settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        Assert.False(await _copier.CanCopyAsync(Day, ModuleId.Symptoms));
        Assert.Equal(CopyStatus.NothingToCopy, (await _copier.CopyAsync(Day, ModuleId.Symptoms)).Status);
        Assert.Null(await _entries.GetAsync(Day, ModuleId.Symptoms));
    }

    [Fact]
    public async Task Other_values_of_the_card_are_kept_when_its_tags_are_hidden()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new NutritionPayload { Tags = ["coffee"], MealCount = 3 });
        await _settings.SetTagHiddenAsync(ModuleId.Nutrition, "tags", "coffee", true);

        var payload = (NutritionPayload)(await _copier.CopyAsync(Day, ModuleId.Nutrition)).Payload!;

        Assert.Null(payload.Tags);
        Assert.Equal(3, payload.MealCount);
    }

    [Fact]
    public async Task Hidden_pain_kinds_are_dropped_and_a_region_without_intensity_disappears()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new PainPayload
        {
            Regions =
            [
                new PainRegion { RegionId = "kneeLeft", Intensity = 5, Kinds = ["dull", "burning"] },
                new PainRegion { RegionId = "kneeRight", Kinds = ["dull"] },
                new PainRegion { RegionId = "head", Intensity = 2 },
            ],
        });
        await _settings.SetTagHiddenAsync(ModuleId.Pain, "kinds", "dull", true);

        var regions = ((PainPayload)(await _copier.CopyAsync(Day, ModuleId.Pain)).Payload!).Regions!;

        Assert.Equal(["kneeLeft", "head"], regions.Select(r => r.RegionId));
        Assert.Equal(["burning"], regions[0].Kinds);
        Assert.Null(regions[1].Kinds);
    }

    [Fact]
    public async Task A_region_marked_without_intensity_or_kinds_is_copied()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new PainPayload
        {
            Regions =
            [
                new PainRegion { RegionId = "kneeLeft" },
                new PainRegion { RegionId = "head", Intensity = 2 },
            ],
        });

        var regions = ((PainPayload)(await _copier.CopyAsync(Day, ModuleId.Pain)).Payload!).Regions!;

        Assert.Equal(["kneeLeft", "head"], regions.Select(r => r.RegionId));
    }

    [Fact]
    public async Task Tags_of_another_module_with_the_same_id_stay_visible()
    {
        await _entries.SaveAsync(Day.AddDays(-1), new MovementPayload { Activities = [new ActivityItem { TagId = "walking", DurationMinutes = 20 }] });
        await _settings.SetTagHiddenAsync(ModuleId.Symptoms, "items", "brainFog", true);

        Assert.True(await _copier.CanCopyAsync(Day, ModuleId.Movement));
    }
}
