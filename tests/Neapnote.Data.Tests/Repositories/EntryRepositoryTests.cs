using Neapnote.Core.Analysis;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Storage;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Repositories;

public sealed class EntryRepositoryTests : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 10, 1);
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 10, 1, 20, 15, 30, 123, TimeSpan.Zero));
    private OpenDatabase _db = null!;

    public async Task InitializeAsync() => _db = await OpenDatabase.CreateAsync();

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Roundtrip_returns_an_equal_entry()
    {
        var entry = Entry.Create(Day, new SleepPayload { Quality = 4, DurationMinutes = 420 }, _clock);

        await _db.Entries.SaveAsync(entry);
        var loaded = await _db.Entries.GetAsync(entry.Id);

        Assert.Equal(entry, loaded);
    }

    [Fact]
    public async Task Saving_reports_a_change_of_the_entries()
    {
        var before = _db.Changes.Version;

        await _db.Entries.SaveAsync(Entry.Create(Day, new EnergyPayload { Overall = 2 }, _clock));

        Assert.NotEqual(before, _db.Changes.Version);
    }

    [Fact]
    public async Task Deleting_reports_a_change_of_the_entries()
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 2 }, _clock);
        await _db.Entries.SaveAsync(entry);
        var before = _db.Changes.Version;

        await _db.Entries.DeleteAsync(entry.Id);

        Assert.NotEqual(before, _db.Changes.Version);
    }

    [Fact]
    public async Task Saving_again_replaces_the_entry()
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 2 }, _clock);
        await _db.Entries.SaveAsync(entry);
        _clock.UtcNow = _clock.UtcNow.AddMinutes(5);
        var changed = entry.WithPayload(new EnergyPayload { Overall = 4 }, _clock);

        await _db.Entries.SaveAsync(changed);

        Assert.Equal(changed, await _db.Entries.GetAsync(entry.Id));
        Assert.Single((await _db.Entries.GetRangeAsync(Day, Day)).Entries);
    }

    [Fact]
    public async Task Range_is_inclusive_and_ordered()
    {
        var before = Entry.Create(Day.AddDays(-1), new NotePayload { Text = "a" }, _clock);
        var second = Entry.Create(Day.AddDays(2), new NotePayload { Text = "b" }, _clock);
        var first = Entry.Create(Day, new NotePayload { Text = "c" }, _clock);
        var after = Entry.Create(Day.AddDays(3), new NotePayload { Text = "d" }, _clock);
        foreach (var entry in new[] { before, second, first, after })
        {
            await _db.Entries.SaveAsync(entry);
        }

        var result = await _db.Entries.GetRangeAsync(Day, Day.AddDays(2));

        Assert.Equal([first.Id, second.Id], result.Entries.Select(e => e.Id));
        Assert.Equal(0, result.SkippedCount);
    }

    [Fact]
    public async Task Delete_removes_the_entry()
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        await _db.Entries.SaveAsync(entry);

        Assert.True(await _db.Entries.DeleteAsync(entry.Id));
        Assert.False(await _db.Entries.DeleteAsync(entry.Id));
        Assert.Null(await _db.Entries.GetAsync(entry.Id));
    }

    [Fact]
    public async Task Invalid_payloads_are_rejected()
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 9 }, _clock);

        await Assert.ThrowsAsync<ArgumentException>(() => _db.Entries.SaveAsync(entry));
    }

    [Fact]
    public async Task A_changed_ciphertext_byte_makes_the_entry_unreadable_and_is_skipped_in_ranges()
    {
        var broken = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        var intact = Entry.Create(Day, new SleepPayload { Quality = 2 }, _clock);
        await _db.Entries.SaveAsync(broken);
        await _db.Entries.SaveAsync(intact);

        await _db.FlipCiphertextByteAsync(broken.Id);

        var ex = await Assert.ThrowsAsync<RecordUnreadableException>(() => _db.Entries.GetAsync(broken.Id));
        Assert.Equal(broken.Id, ex.EntryId);
        Assert.Null(ex.InnerException);

        var result = await _db.Entries.GetRangeAsync(Day, Day);
        Assert.Equal([intact.Id], result.Entries.Select(e => e.Id));
        Assert.Equal(1, result.SkippedCount);
        Assert.Equal(broken.Id, Guid.Parse(Assert.Single(result.SkippedIds)));
        var withCrashes = await _db.Entries.GetRangeOfModulesAsync(Day, Day, [ModuleId.Energy], ModuleId.Crash);
        Assert.Equal(result.SkippedIds, withCrashes.SkippedIds);
    }

    [Theory]
    [InlineData("day", "2026-10-02")]
    [InlineData("module", "sleep")]
    [InlineData("payload_version", 2)]
    public async Task Swapped_associated_data_makes_the_entry_unreadable(string column, object value)
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        await _db.Entries.SaveAsync(entry);

        await _db.ExecuteAsync($"UPDATE entries SET {column} = $value WHERE id = $id;",
            ("$value", value), ("$id", entry.Id.ToString("D")));

        await Assert.ThrowsAsync<RecordUnreadableException>(() => _db.Entries.GetAsync(entry.Id));
    }

    [Fact]
    public async Task Swapped_payloads_between_entries_are_unreadable()
    {
        var a = Entry.Create(Day, new EnergyPayload { Overall = 1 }, _clock);
        var b = Entry.Create(Day.AddDays(1), new EnergyPayload { Overall = 5 }, _clock);
        await _db.Entries.SaveAsync(a);
        await _db.Entries.SaveAsync(b);

        await _db.ExecuteAsync("""
            UPDATE entries SET (nonce, ciphertext, tag) =
                (SELECT nonce, ciphertext, tag FROM entries WHERE id = $b)
            WHERE id = $a;
            """, ("$a", a.Id.ToString("D")), ("$b", b.Id.ToString("D")));

        var result = await _db.Entries.GetRangeAsync(Day, Day.AddDays(1));
        Assert.Equal([b.Id], result.Entries.Select(e => e.Id));
        Assert.Equal(1, result.SkippedCount);
    }

    [Fact]
    public async Task Unreadable_entries_are_never_deleted()
    {
        var entry = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        await _db.Entries.SaveAsync(entry);
        await _db.ExecuteAsync("UPDATE entries SET tag = zeroblob(16);");

        await _db.Entries.GetRangeAsync(Day, Day);
        await Assert.ThrowsAsync<RecordUnreadableException>(() => _db.Entries.GetAsync(entry.Id));

        Assert.Equal(1, (await _db.Entries.GetRangeAsync(Day, Day)).SkippedCount);
    }

    [Fact]
    public async Task Module_query_returns_only_that_module_in_day_and_creation_order()
    {
        var later = Entry.Create(Day.AddDays(2), new CrashPayload { StartUtc = _clock.UtcNow }, _clock);
        var other = Entry.Create(Day, new NotePayload { Text = "x" }, _clock);
        var earlier = Entry.Create(Day, new CrashPayload { StartUtc = _clock.UtcNow }, _clock);
        foreach (var entry in new[] { later, other, earlier })
        {
            await _db.Entries.SaveAsync(entry);
        }

        var result = await _db.Entries.GetModuleAsync(ModuleId.Crash);

        Assert.Equal([earlier.Id, later.Id], result.Entries.Select(e => e.Id));
        Assert.Equal(0, result.SkippedCount);
    }

    [Fact]
    public async Task Module_query_limits_by_day_bounds_inclusively_and_each_bound_is_optional()
    {
        var days = new[] { -1, 0, 1, 2 };
        var ids = new List<Guid>();
        foreach (var offset in days)
        {
            var entry = Entry.Create(Day.AddDays(offset), new CrashPayload { StartUtc = _clock.UtcNow }, _clock);
            ids.Add(entry.Id);
            await _db.Entries.SaveAsync(entry);
        }

        Assert.Equal(ids[1..3], (await _db.Entries.GetModuleAsync(ModuleId.Crash, Day, Day.AddDays(1))).Entries.Select(e => e.Id));
        Assert.Equal(ids[1..], (await _db.Entries.GetModuleAsync(ModuleId.Crash, from: Day)).Entries.Select(e => e.Id));
        Assert.Equal(ids[..2], (await _db.Entries.GetModuleAsync(ModuleId.Crash, to: Day)).Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task Module_query_skips_and_counts_unreadable_entries()
    {
        var broken = Entry.Create(Day, new CrashPayload { StartUtc = _clock.UtcNow }, _clock);
        var intact = Entry.Create(Day.AddDays(1), new CrashPayload { StartUtc = _clock.UtcNow }, _clock);
        await _db.Entries.SaveAsync(broken);
        await _db.Entries.SaveAsync(intact);
        await _db.FlipCiphertextByteAsync(broken.Id);

        var result = await _db.Entries.GetModuleAsync(ModuleId.Crash);

        Assert.Equal([intact.Id], result.Entries.Select(e => e.Id));
        Assert.Equal(1, result.SkippedCount);
    }

    [Fact]
    public async Task RangeWithModule_finds_a_module_entry_before_the_period_and_every_entry_inside_it()
    {
        var oldCrash = Entry.Create(Day.AddDays(-40), new CrashPayload { StartUtc = _clock.UtcNow.AddDays(-40) }, _clock);
        var oldEnergy = Entry.Create(Day.AddDays(-40), new EnergyPayload { Overall = 2 }, _clock);
        var energy = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        var crash = Entry.Create(Day, new CrashPayload { StartUtc = _clock.UtcNow }, _clock);
        var lateCrash = Entry.Create(Day.AddDays(30), new CrashPayload { StartUtc = _clock.UtcNow.AddDays(30) }, _clock);
        foreach (var entry in new[] { oldCrash, oldEnergy, energy, crash, lateCrash })
        {
            await _db.Entries.SaveAsync(entry);
        }

        var result = await _db.Entries.GetRangeWithModuleAsync(Day, Day.AddDays(1), ModuleId.Crash);

        // The crash inside the period appears once, although both conditions match it.
        // Entries of one day share the creation time here, so only the order of the days is defined.
        Assert.Equal(new[] { oldCrash.Id, energy.Id, crash.Id, lateCrash.Id }.Order(), result.Entries.Select(e => e.Id).Order());
        Assert.Equal(result.Entries.Select(e => e.Day).Order(), result.Entries.Select(e => e.Day));
        Assert.Equal(0, result.SkippedCount);
    }

    [Fact]
    public async Task RangeWithModule_counts_an_unreadable_entry_once()
    {
        var crash = Entry.Create(Day.AddDays(-40), new CrashPayload { StartUtc = _clock.UtcNow.AddDays(-40) }, _clock);
        var energy = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        await _db.Entries.SaveAsync(crash);
        await _db.Entries.SaveAsync(energy);
        await _db.FlipCiphertextByteAsync(crash.Id);

        var result = await _db.Entries.GetRangeWithModuleAsync(Day, Day, ModuleId.Crash);

        Assert.Equal([energy.Id], result.Entries.Select(e => e.Id));
        Assert.Equal(1, result.SkippedCount);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task RangeOfModules_returns_exactly_the_entries_the_analysis_selects(bool crashOn, bool noteOn)
    {
        var all = new List<Entry>();
        foreach (var offset in new[] { -40, -1, 0, 1, 2, 30 })
        {
            var day = Day.AddDays(offset);
            all.Add(Entry.Create(day, new EnergyPayload { Overall = 3 }, _clock));
            all.Add(Entry.Create(day, new SleepPayload { Quality = 2 }, _clock));
            all.Add(Entry.Create(day, new PainPayload { Regions = [new PainRegion { RegionId = "kneeLeft", Intensity = 4 }] }, _clock));
            all.Add(Entry.Create(day, new NotePayload { Text = "n" }, _clock));
            all.Add(Entry.Create(day, new CrashPayload { StartUtc = _clock.UtcNow.AddDays(offset) }, _clock));
        }

        foreach (var entry in all)
        {
            await _db.Entries.SaveAsync(entry);
        }

        var enabled = new HashSet<ModuleId> { ModuleId.Energy, ModuleId.Pain };
        if (crashOn)
        {
            enabled.Add(ModuleId.Crash);
        }

        if (noteOn)
        {
            enabled.Add(ModuleId.Note);
        }

        var (from, to) = (Day.AddDays(-1), Day.AddDays(1));
        var load = AnalysisModules.ToLoad(enabled);

        var result = await _db.Entries.GetRangeOfModulesAsync(from, to, load, AnalysisModules.Always);

        var expected = all.Where(e => (e.Day >= from && e.Day <= to && load.Contains(e.Module))
                                      || e.Module == AnalysisModules.Always);
        Assert.Equal(expected.Select(e => e.Id).Order(), result.Entries.Select(e => e.Id).Order());
        Assert.Equal(result.Entries.Select(e => e.Day).Order(), result.Entries.Select(e => e.Day));
        Assert.DoesNotContain(result.Entries, e => e.Module is ModuleId.Note or ModuleId.Sleep);
        Assert.Equal(6, result.Entries.Count(e => e.Module == ModuleId.Crash));
        Assert.Equal(0, result.SkippedCount);
    }

    [Fact]
    public async Task RangeOfModules_does_not_read_records_of_other_modules()
    {
        var note = Entry.Create(Day, new NotePayload { Text = "n" }, _clock);
        var energy = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        await _db.Entries.SaveAsync(note);
        await _db.Entries.SaveAsync(energy);
        await _db.FlipCiphertextByteAsync(note.Id);

        var result = await _db.Entries.GetRangeOfModulesAsync(Day, Day, [ModuleId.Energy], ModuleId.Crash);

        Assert.Equal([energy.Id], result.Entries.Select(e => e.Id));
        Assert.Equal(0, result.SkippedCount);
    }

    [Fact]
    public async Task RangeOfModules_counts_an_unreadable_record_of_a_chosen_module()
    {
        var energy = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        var crash = Entry.Create(Day.AddDays(-40), new CrashPayload { StartUtc = _clock.UtcNow.AddDays(-40) }, _clock);
        await _db.Entries.SaveAsync(energy);
        await _db.Entries.SaveAsync(crash);
        await _db.FlipCiphertextByteAsync(energy.Id);
        await _db.FlipCiphertextByteAsync(crash.Id);

        var result = await _db.Entries.GetRangeOfModulesAsync(Day, Day, [ModuleId.Energy], ModuleId.Crash);

        Assert.Empty(result.Entries);
        Assert.Equal(2, result.SkippedCount);
    }

    [Fact]
    public async Task RangeOfModules_returns_crashes_outside_the_range_also_with_the_crash_module_off()
    {
        var before = Entry.Create(Day.AddDays(-400), new CrashPayload { StartUtc = _clock.UtcNow.AddDays(-400) }, _clock);
        var after = Entry.Create(Day.AddDays(5), new CrashPayload { StartUtc = _clock.UtcNow.AddDays(5) }, _clock);
        var energyBefore = Entry.Create(Day.AddDays(-400), new EnergyPayload { Overall = 3 }, _clock);
        var energy = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        foreach (var entry in new[] { before, after, energyBefore, energy })
        {
            await _db.Entries.SaveAsync(entry);
        }

        // The crash module is off: ToLoad has no crash, the crashes come through "always".
        var load = AnalysisModules.ToLoad(new HashSet<ModuleId> { ModuleId.Energy });
        var result = await _db.Entries.GetRangeOfModulesAsync(Day, Day, load, AnalysisModules.Always);

        Assert.Equal(new[] { before.Id, energy.Id, after.Id }, result.Entries.Select(e => e.Id));
    }

    [Fact]
    public async Task RangeOfModules_with_no_modules_returns_only_the_crashes()
    {
        var energy = Entry.Create(Day, new EnergyPayload { Overall = 3 }, _clock);
        var oldCrash = Entry.Create(Day.AddDays(-40), new CrashPayload { StartUtc = _clock.UtcNow.AddDays(-40) }, _clock);
        var crash = Entry.Create(Day, new CrashPayload { StartUtc = _clock.UtcNow }, _clock);
        foreach (var entry in new[] { energy, oldCrash, crash })
        {
            await _db.Entries.SaveAsync(entry);
        }

        var result = await _db.Entries.GetRangeOfModulesAsync(Day, Day, [], ModuleId.Crash);

        Assert.Equal(new[] { oldCrash.Id, crash.Id }, result.Entries.Select(e => e.Id));
        Assert.Equal(0, result.SkippedCount);
    }
}
