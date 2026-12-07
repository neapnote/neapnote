using Neapnote.Ui.Components;

namespace Neapnote.Ui.Tests.Components;

public class ScaleStepTests
{
    [Theory]
    [InlineData(525, 510, 540)] // 8:45 on the grid
    [InlineData(437, 435, 450)] // a duration taken over from Health Connect lies between two steps
    [InlineData(0, 0, 15)]
    [InlineData(840, 825, 840)]
    [InlineData(8, 0, 15)]
    [InlineData(838, 825, 840)]
    public void Sleep_goes_to_the_next_quarter_of_an_hour(int value, int down, int up)
    {
        Assert.Equal(down, ScaleStep.Down(value, 0, 840, 15));
        Assert.Equal(up, ScaleStep.Up(value, 0, 840, 15));
    }

    [Fact]
    public void A_value_above_the_range_comes_back_to_the_maximum_and_never_rises()
    {
        Assert.Equal(240, ScaleStep.Down(600, 0, 240, 5));
        Assert.Equal(240, ScaleStep.Up(600, 0, 240, 5));
    }

    [Fact]
    public void A_value_below_the_range_comes_back_into_it()
    {
        Assert.Equal(1, ScaleStep.Down(-3, 1, 10, 3));
        Assert.Equal(1, ScaleStep.Up(-3, 1, 10, 3));
    }

    [Fact]
    public void The_grid_starts_at_the_minimum()
    {
        Assert.Equal(1, ScaleStep.Down(4, 1, 10, 3));
        Assert.Equal(7, ScaleStep.Up(4, 1, 10, 3));
        Assert.Equal(4, ScaleStep.Down(5, 1, 10, 3));
        Assert.Equal(7, ScaleStep.Up(5, 1, 10, 3));
    }

    [Fact]
    public void A_maximum_beside_the_grid_is_still_reached_and_left()
    {
        Assert.Equal(11, ScaleStep.Up(10, 1, 11, 3));
        Assert.Equal(10, ScaleStep.Down(11, 1, 11, 3));
    }
}
