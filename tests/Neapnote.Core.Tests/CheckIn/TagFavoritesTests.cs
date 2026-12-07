using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Core.Tests.Fakes;

namespace Neapnote.Core.Tests.CheckIn;

public class TagFavoritesTests
{
    private static readonly DateOnly Day = new(2026, 10, 30);
    private static readonly IClock Clock = new FakeClock(new DateTimeOffset(2026, 10, 30, 8, 0, 0, TimeSpan.Zero));
    private static readonly string Custom = "c:0123456789abcdef0123456789abcdef";

    private static readonly string[] All =
        [.. ModuleCatalog.SymptomTags.Select(t => t.Id), Custom];

    private static Entry Symptoms(DateOnly day, params string[] tags) =>
        Entry.Create(day, new SymptomsPayload { Items = tags.Select(t => new SymptomItem { TagId = t }).ToList() }, Clock);

    private static TagOrder Order(params Entry[] entries) =>
        TagFavorites.Order(entries, Day, ModuleId.Symptoms, "items", All);

    [Fact]
    public void Without_entries_there_are_no_favorites_and_the_catalog_order_stays()
    {
        var order = Order();

        Assert.Empty(order.Favorites);
        Assert.Equal(All, order.Others);
    }

    [Fact]
    public void Tags_are_ranked_by_number_of_entries_then_catalog_position()
    {
        var order = Order(
            Symptoms(Day.AddDays(-1), "dizziness", "brainFog"),
            Symptoms(Day.AddDays(-2), "dizziness", Custom),
            Symptoms(Day.AddDays(-3), "dizziness", Custom, "fatigue"));

        Assert.Equal(["dizziness", Custom, "fatigue", "brainFog"], order.Favorites);
    }

    [Fact]
    public void At_most_five_favorites_and_the_rest_follows_in_catalog_order()
    {
        var order = Order(Symptoms(Day, "nausea", "soreThroat", "fluLike", "dizziness", "brainFog", "fatigue", Custom));

        Assert.Equal(5, order.Favorites.Count);
        Assert.Equal(["fatigue", "brainFog", "dizziness", "fluLike", "soreThroat"], order.Favorites);
        Assert.Equal(["palpitations", "breathlessness", "sensorySensitivity", "nausea", Custom], order.Others);
    }

    [Fact]
    public void Only_the_thirty_days_up_to_the_chosen_day_count()
    {
        var order = Order(
            Symptoms(Day.AddDays(-29), "fatigue"),
            Symptoms(Day.AddDays(-30), "brainFog"),
            Symptoms(Day.AddDays(1), "nausea"));

        Assert.Equal(["fatigue"], order.Favorites);
    }

    [Fact]
    public void Other_modules_and_unknown_tags_are_ignored()
    {
        var order = Order(
            Entry.Create(Day, new MovementPayload { Activities = [new ActivityItem { TagId = "walking" }] }, Clock),
            Symptoms(Day, "removedTag", "fatigue"));

        Assert.Equal(["fatigue"], order.Favorites);
        Assert.DoesNotContain("removedTag", order.Others);
    }

    [Fact]
    public void A_tag_counts_once_per_entry()
    {
        var order = Order(Symptoms(Day, "fatigue", "fatigue"), Symptoms(Day.AddDays(-1), "brainFog"));

        Assert.Equal(["fatigue", "brainFog"], order.Favorites);
    }

    [Fact]
    public async Task Service_reads_the_window_from_the_repository()
    {
        var repository = new InMemoryEntryRepository();
        var entry = Symptoms(Day.AddDays(-5), "palpitations");
        repository.Entries[entry.Id] = entry;

        var order = await new TagFavorites(repository, new EntryChanges()).LoadAsync(Day, ModuleId.Symptoms, "items", All);

        Assert.Equal(["palpitations"], order.Favorites);
    }

    [Fact]
    public async Task The_fields_of_one_day_share_one_query()
    {
        var repository = new InMemoryEntryRepository();
        var favorites = new TagFavorites(repository, new EntryChanges());

        await favorites.LoadAsync(Day, ModuleId.Symptoms, "items", All);
        await favorites.LoadAsync(Day, ModuleId.Symptoms, "triggers", All);
        await favorites.LoadAsync(Day, ModuleId.Symptoms, "items", All);

        Assert.Equal(1, repository.RangeQueries);
    }

    [Fact]
    public async Task A_saved_entry_shows_in_the_next_favorites()
    {
        var repository = new InMemoryEntryRepository();
        var changes = new EntryChanges();
        var favorites = new TagFavorites(repository, changes);
        await favorites.LoadAsync(Day, ModuleId.Symptoms, "items", All);

        var entry = Symptoms(Day, "palpitations");
        repository.Entries[entry.Id] = entry;
        changes.Notify();
        var order = await favorites.LoadAsync(Day, ModuleId.Symptoms, "items", All);

        Assert.Equal(["palpitations"], order.Favorites);
    }

    [Fact]
    public void Hidden_tags_are_never_favorites_and_the_next_tag_takes_the_place()
    {
        string[] visible = [.. All.Where(id => id != "dizziness")];
        var entries = new[]
        {
            Symptoms(Day.AddDays(-1), "dizziness", "brainFog"),
            Symptoms(Day.AddDays(-2), "dizziness", "fatigue"),
            Symptoms(Day.AddDays(-3), "dizziness"),
        };

        var order = TagFavorites.Order(entries, Day, ModuleId.Symptoms, "items", visible);

        Assert.Equal(["fatigue", "brainFog"], order.Favorites);
        Assert.DoesNotContain("dizziness", order.Others);
    }

    [Fact]
    public void Only_the_last_changed_entry_of_a_day_counts()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 10, 30, 8, 0, 0, TimeSpan.Zero));
        var older = Entry.Create(Day, new SymptomsPayload { Items = [new SymptomItem { TagId = "nausea" }] }, clock);
        clock.Advance(TimeSpan.FromMinutes(1));
        var newer = Entry.Create(Day, new SymptomsPayload { Items = [new SymptomItem { TagId = "fatigue" }] }, clock);

        var order = Order(older, newer, Symptoms(Day.AddDays(-1), "brainFog"));

        Assert.Equal(["fatigue", "brainFog"], order.Favorites);
    }
}
