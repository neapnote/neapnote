using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using Neapnote.Core.Settings;
using static Neapnote.Core.Tests.Health.HealthSamples;

namespace Neapnote.Core.Tests.Backup;

/// <summary>Health values in a merge: the device wins, the file fills gaps.</summary>
public class BackupHealthMergerTests
{
    private static readonly DateTimeOffset Now = Utc(2026, 11, 2, 10);
    private static readonly DateOnly Day = new(2026, 11, 1);

    private static BackupData File(IReadOnlyList<HealthSample>? samples = null, IReadOnlyList<HealthDay>? days = null) =>
        new(Now, [], new Dictionary<string, string>(), samples ?? [], days ?? []);

    /// <param name="samples">Stored raw values, by ID.</param>
    /// <param name="copies">Stored raw values that may be copies (the service picks them; see <see cref="DeviceHealth"/>).</param>
    private static DeviceEntries Device(IEnumerable<HealthSample>? samples = null, IEnumerable<HealthDay>? days = null,
        IEnumerable<DateOnly>? unreadableDays = null, IEnumerable<DeviceSampleCopy>? copies = null)
    {
        var list = (samples ?? []).ToList();
        return new DeviceEntries([], [], false)
        {
            Health = new DeviceHealth(
                list.Select(s => s.Id).ToHashSet(),
                (copies ?? []).ToList(),
                (days ?? []).ToDictionary(d => d.Day),
                (unreadableDays ?? []).ToHashSet()),
        };
    }

    private static DeviceSampleCopy Copy(HealthSample sample, bool readable = true) =>
        new(sample.Kind, sample.Origin, sample.StartUtc, sample.EndUtc, readable ? sample.Payload : null);

    private static MergePlan Plan(BackupData file, DeviceEntries device) =>
        BackupMerger.Plan(file, device, AppSettings.CreateDefaults());

    private static HealthSample Steps(DateTimeOffset start, string? id = null) =>
        Value(HealthDataKind.Steps, 100, start, id: id);

    [Fact]
    public void Raw_values_the_device_lacks_are_added()
    {
        var known = Steps(Utc(2026, 11, 1, 9), "same-id");
        var copy = Steps(Utc(2026, 11, 1, 10), "device-id");
        var fresh = Steps(Utc(2026, 10, 1, 9), "file-only");
        var sameStart = copy with { Id = "next-item", Payload = new HealthPayload { Value = 7 } };

        var plan = Plan(File([known with { Payload = new HealthPayload { Value = 1 } }, copy with { Id = "other-id" }, fresh, sameStart]),
            Device([known, copy], copies: [Copy(copy)]));

        Assert.Equal([fresh, sameStart], plan.HealthSamples);
        Assert.Equal(2, plan.Summary.HealthDaysAdded);
    }

    [Fact]
    public void A_stored_value_with_another_end_is_no_copy()
    {
        var stored = Steps(Utc(2026, 11, 1, 9), "device-id");
        var longer = stored with { Id = "file-id", EndUtc = stored.EndUtc.AddMinutes(1) };

        var plan = Plan(File([longer]), Device([stored], copies: [Copy(stored)]));

        Assert.Equal([longer], plan.HealthSamples);
    }

    [Fact]
    public void Each_stored_copy_stands_for_one_value_of_the_file()
    {
        var item = Steps(Utc(2026, 11, 1, 9), "device-1");
        var twin = item with { Id = "file-2" };

        var plan = Plan(File([item with { Id = "file-1" }, twin]), Device([item], copies: [Copy(item)]));

        Assert.Equal([twin], plan.HealthSamples);
    }

    [Fact]
    public void An_unreadable_raw_value_on_the_device_blocks_one_value_with_its_times()
    {
        // The stored row cannot be compared; with the same times it may be the same record.
        var stored = Steps(Utc(2026, 11, 1, 9), "unreadable");
        var first = stored with { Id = "file-1", Payload = new HealthPayload { Value = 5 } };
        var second = stored with { Id = "file-2", Payload = new HealthPayload { Value = 6 } };

        var plan = Plan(File([first, second]), Device([stored], copies: [Copy(stored, readable: false)]));

        Assert.Equal([second], plan.HealthSamples);
    }

    [Fact]
    public void A_readable_copy_is_matched_before_an_unreadable_one()
    {
        var readable = Steps(Utc(2026, 11, 1, 9), "device-1");
        var unreadable = readable with { Id = "device-2" };
        var same = readable with { Id = "file-1" };
        var other = readable with { Id = "file-2", Payload = new HealthPayload { Value = 5 } };

        var plan = Plan(File([other, same]), Device([readable, unreadable],
            copies: [Copy(readable), Copy(unreadable, readable: false)]));

        Assert.Empty(plan.HealthSamples);
    }

    [Fact]
    public void A_day_the_device_lacks_comes_from_the_file()
    {
        var day = new HealthDay(Day.AddYears(-1)) { Steps = new HealthValue(4000, Garmin) };

        var plan = Plan(File(days: [day]), Device(days: [new HealthDay(Day) { Steps = new HealthValue(1, Garmin) }]));

        Assert.Equal([day], plan.HealthDays);
        Assert.Equal(1, plan.Summary.HealthDaysAdded);
    }

    [Fact]
    public void On_a_day_both_have_the_device_fields_win_and_only_empty_ones_are_filled()
    {
        var device = new HealthDay(Day) { Steps = new HealthValue(1200, Garmin) };
        var file = new HealthDay(Day) { Steps = new HealthValue(9999, Other), RestingHeartRate = new HealthValue(55, Other) };

        var merged = Assert.Single(Plan(File(days: [file]), Device(days: [device])).HealthDays);

        Assert.Equal(new HealthValue(1200, Garmin), merged.Steps);
        Assert.Equal(new HealthValue(55, Other), merged.RestingHeartRate);
    }

    [Fact]
    public void A_day_the_file_adds_nothing_to_is_not_written()
    {
        var device = new HealthDay(Day) { Steps = new HealthValue(1200, Garmin) };

        var plan = Plan(File(days: [device with { Steps = new HealthValue(1, Other) }]), Device(days: [device]));

        Assert.Empty(plan.HealthDays);
        Assert.Equal(0, plan.Summary.HealthDaysAdded);
    }

    [Fact]
    public void An_unreadable_day_on_the_device_is_left_alone()
    {
        var plan = Plan(File(days: [new HealthDay(Day) { Steps = new HealthValue(1, Other) }]), Device(unreadableDays: [Day]));

        Assert.Empty(plan.HealthDays);
    }

    [Fact]
    public void Days_count_once_whether_a_raw_value_or_a_day_value_is_added()
    {
        var plan = Plan(File(
            [Steps(Utc(2026, 11, 1, 9)), Steps(Utc(2026, 11, 1, 11)), Steps(Utc(2026, 10, 31, 9))],
            [new HealthDay(Day) { Steps = new HealthValue(1, Other) }, new HealthDay(Day.AddDays(-5)) { Steps = new HealthValue(1, Other) }]),
            Device());

        Assert.Equal(3, plan.Summary.HealthDaysAdded);
    }

    [Fact]
    public void A_device_with_only_health_values_can_merge()
    {
        Assert.True(Plan(File(), Device([Steps(Utc(2026, 11, 1, 9))])).DeviceHasData);
        Assert.True(Plan(File(), Device(days: [new HealthDay(Day) { Steps = new HealthValue(1, Garmin) }])).DeviceHasData);
        Assert.False(Plan(File(), Device()).DeviceHasData);
    }
}
