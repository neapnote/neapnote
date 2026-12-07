using Neapnote.Core.Modules;

namespace Neapnote.Core.Tests.Modules;

public class IntensityTests
{
    [Theory]
    [InlineData(DetailLevel.Minimal, IntensityInput.Buttons)]
    [InlineData(DetailLevel.Standard, IntensityInput.Slider)]
    [InlineData(DetailLevel.Detailed, IntensityInput.Slider)]
    public void Input_depends_on_detail_level(DetailLevel level, IntensityInput expected)
    {
        Assert.Equal(expected, Intensity.InputFor(level));
    }

    [Theory]
    [InlineData(IntensityBand.None, 0)]
    [InlineData(IntensityBand.Mild, 3)]
    [InlineData(IntensityBand.Moderate, 6)]
    [InlineData(IntensityBand.Severe, 9)]
    public void Buttons_store_fixed_values(IntensityBand band, int expected)
    {
        Assert.Equal(expected, Intensity.ToValue(band));
        Assert.Equal(band, Intensity.ToBand(expected));
    }

    [Theory]
    [InlineData(0, IntensityBand.None)]
    [InlineData(1, IntensityBand.Mild)]
    [InlineData(4, IntensityBand.Mild)]
    [InlineData(5, IntensityBand.Moderate)]
    [InlineData(7, IntensityBand.Moderate)]
    [InlineData(8, IntensityBand.Severe)]
    [InlineData(10, IntensityBand.Severe)]
    public void Slider_values_map_to_the_nearest_button(int value, IntensityBand expected)
    {
        Assert.Equal(expected, Intensity.ToBand(value));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(11)]
    public void Out_of_range_values_have_no_band(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Intensity.ToBand(value));
    }
}
