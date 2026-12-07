using Neapnote.Core.Entries;
using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Modules;

public class PainKindScopeTests
{
    [Theory]
    [InlineData("headache", "head", true)]
    [InlineData("headache", "backOfHead", true)]
    [InlineData("headache", "neck", false)]
    [InlineData("headache", "footLeft", false)]
    [InlineData("joint", "kneeRight", true)]
    [InlineData("joint", "handLeft", true)]
    [InlineData("joint", "lowerBack", true)]
    [InlineData("joint", "neck", true)]
    [InlineData("joint", "abdomen", false)]
    [InlineData("joint", "chest", false)]
    [InlineData("joint", "thighLeft", false)]
    [InlineData("joint", "forearmRight", false)]
    [InlineData("joint", "head", false)]
    [InlineData("muscle", "thighLeft", true)]
    [InlineData("muscle", "abdomen", true)]
    [InlineData("muscle", "head", false)]
    [InlineData("burning", "footRight", true)]
    [InlineData("tingling", "head", true)]
    [InlineData("c:0123456789abcdef0123456789abcdef", "abdomen", true)]
    [InlineData("dull", "toe", false)]
    public void Kinds_fit_only_where_they_make_sense(string kind, string region, bool expected)
    {
        Assert.Equal(expected, PainKindScope.Applies(kind, region));
    }

    [Fact]
    public void Every_catalog_kind_fits_at_least_one_region()
    {
        Assert.All(ModuleCatalog.PainKinds, k => Assert.Contains(BodyRegions.All, r => PainKindScope.Applies(k.Id, r.Id)));
    }

    [Fact]
    public void A_kind_on_a_region_it_does_not_fit_is_invalid()
    {
        var payload = new PainPayload { Regions = [new PainRegion { RegionId = "footLeft", Kinds = ["headache"] }] };

        Assert.Equal(["regions[0].kinds"], payload.GetInvalidFields());
    }
}

