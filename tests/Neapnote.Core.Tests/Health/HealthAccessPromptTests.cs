using Neapnote.Core.Health;

namespace Neapnote.Core.Tests.Health;

public class HealthAccessPromptTests
{
    private static readonly DateOnly Day = new(2026, 11, 8);

    [Fact]
    public void It_asks_at_most_once_a_day_and_three_times_in_all()
    {
        var state = HealthAccessPromptState.Empty;
        var asked = new List<DateOnly>();
        for (var day = Day; day < Day.AddDays(7); day = day.AddDays(1))
        {
            for (var start = 0; start < 2; start++)
            {
                if (HealthAccessPrompt.IsDue(state, day))
                {
                    asked.Add(day);
                    state = HealthAccessPrompt.Shown(state, day);
                }
            }
        }

        Assert.Equal([Day, Day.AddDays(1), Day.AddDays(2)], asked);
    }

    [Fact]
    public void Only_the_third_time_is_the_last()
    {
        Assert.False(HealthAccessPrompt.IsLast(HealthAccessPromptState.Empty));
        Assert.False(HealthAccessPrompt.IsLast(new HealthAccessPromptState(1, Day)));
        Assert.True(HealthAccessPrompt.IsLast(new HealthAccessPromptState(2, Day)));
    }
}
