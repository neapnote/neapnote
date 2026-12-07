using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Modules;

public class CyclePhaseRulesTests
{
    [Fact]
    public void Yes_leaves_only_the_menstrual_phase()
    {
        Assert.Equal(["menstrual"], CyclePhaseRules.Allowed(true).Select(p => p.Id));
    }

    [Fact]
    public void No_leaves_the_other_phases()
    {
        Assert.Equal(["follicular", "ovulation", "luteal"], CyclePhaseRules.Allowed(false).Select(p => p.Id));
    }

    [Fact]
    public void Not_recorded_offers_every_phase()
    {
        Assert.Equal(ModuleCatalog.CyclePhases.Select(p => p.Id), CyclePhaseRules.Allowed(null).Select(p => p.Id));
    }

    [Theory]
    [InlineData(true, "luteal")]
    [InlineData(false, "menstrual")]
    public void A_phase_that_contradicts_the_answer_is_invalid(bool menstruating, string phase)
    {
        var payload = new CyclePayload { Menstruating = menstruating, Phase = phase };

        Assert.Equal(["phase"], payload.GetInvalidFields());
    }

    [Theory]
    [InlineData(true, "menstrual")]
    [InlineData(false, "luteal")]
    [InlineData(null, "ovulation")]
    public void A_phase_that_fits_is_valid(bool? menstruating, string phase)
    {
        Assert.Empty(new CyclePayload { Menstruating = menstruating, Phase = phase }.GetInvalidFields());
    }

    [Fact]
    public void An_unknown_phase_is_reported_once()
    {
        Assert.Equal(["phase"], new CyclePayload { Menstruating = true, Phase = "other" }.GetInvalidFields());
    }

    [Fact]
    public void Changing_the_answer_removes_a_phase_that_no_longer_fits_and_sets_nothing()
    {
        var payload = new CyclePayload { Phase = "luteal" };

        Assert.Null(payload.WithMenstruating(true).Phase);
        Assert.Equal("luteal", payload.WithMenstruating(false).Phase);
        Assert.Null(payload.WithMenstruating(null).Menstruating);
        Assert.Null(new CyclePayload().WithMenstruating(true).Phase);
        Assert.Null(new CyclePayload { Menstruating = true, Phase = "menstrual" }.WithMenstruating(false).Phase);
    }
}
