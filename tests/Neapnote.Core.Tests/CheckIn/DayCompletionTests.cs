using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.CheckIn;

public class DayCompletionTests
{
    private static bool Complete(ModuleId[] enabled, params ModulePayload[] payloads) =>
        DayCompletion.IsComplete(enabled, payloads.ToDictionary(p => p.Module));

    public static TheoryData<ModulePayload, bool> Basics => new()
    {
        { new EnergyPayload { Overall = 3 }, true },
        { new EnergyPayload { Mood = 3 }, false },
        { new SleepPayload { Quality = 3 }, true },
        { new SleepPayload { DurationMinutes = 400 }, false },
        { new StrainPayload { Overall = 0 }, true },
        { new StrainPayload { Physical = 3 }, false },
        { new MovementPayload { Rating = 3 }, true },
        { new MovementPayload { Activities = [new ActivityItem { TagId = "walking" }] }, true },
        { new MovementPayload(), false },
        { new HydrationPayload { FluidSufficient = false, SaltSufficient = true }, true },
        { new HydrationPayload { FluidSufficient = true }, false },
        { new HydrationPayload { FluidMilliliters = 1000 }, false },
        { new CyclePayload { Menstruating = false }, true },
        { new CyclePayload { Phase = "luteal" }, false },
    };

    [Theory]
    [MemberData(nameof(Basics))]
    public void The_basics_of_a_module_decide_and_details_do_not(ModulePayload payload, bool expected) =>
        Assert.Equal(expected, Complete([payload.Module], payload));

    [Fact]
    public void Every_counted_module_must_have_its_basics()
    {
        ModuleId[] enabled = [ModuleId.Energy, ModuleId.Sleep];

        Assert.False(Complete(enabled, new EnergyPayload { Overall = 3 }));
        Assert.True(Complete(enabled, new EnergyPayload { Overall = 3 }, new SleepPayload { Quality = 3 }));
    }

    [Theory]
    [InlineData(ModuleId.Pain)]
    [InlineData(ModuleId.Symptoms)]
    [InlineData(ModuleId.Nutrition)]
    [InlineData(ModuleId.Medication)]
    [InlineData(ModuleId.Note)]
    [InlineData(ModuleId.Crash)]
    public void Modules_that_may_stay_empty_do_not_hold_a_day_back_and_do_not_complete_it(ModuleId optional)
    {
        Assert.True(Complete([ModuleId.Energy, optional], new EnergyPayload { Overall = 3 }));
        Assert.False(Complete([optional]));
    }

    [Fact]
    public void Remembering_keeps_each_day_once_and_drops_the_oldest()
    {
        var first = new DateOnly(2026, 1, 1);
        var days = Enumerable.Range(0, DayCompletion.MaxRememberedDays).Select(first.AddDays).ToList();

        var remembered = DayCompletion.Remember(days, first.AddDays(DayCompletion.MaxRememberedDays));

        Assert.Equal(DayCompletion.MaxRememberedDays, remembered.Count);
        Assert.Equal(first.AddDays(1), remembered[0]);
        Assert.Equal(remembered, DayCompletion.Remember(remembered, remembered[5]));
    }
}
