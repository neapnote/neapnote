using Neapnote.Core.Platform;

namespace Neapnote.Core.Tests.Platform;

public class ScreenAwakeCounterTests
{
    private readonly List<bool> _applied = [];

    private ScreenAwakeCounter Counter() => new(on => _applied.Add(on));

    [Fact]
    public void Overlapping_requests_turn_it_on_once_and_off_after_the_last()
    {
        var counter = Counter();

        var first = counter.Acquire();
        var second = counter.Acquire();
        first.Dispose();
        Assert.Equal([true], _applied);
        Assert.Equal(1, counter.Active);

        second.Dispose();
        Assert.Equal([true, false], _applied);
        Assert.Equal(0, counter.Active);
    }

    [Fact]
    public void Disposing_twice_releases_once()
    {
        var counter = Counter();
        var first = counter.Acquire();
        var second = counter.Acquire();

        first.Dispose();
        first.Dispose();

        Assert.Equal(1, counter.Active);
        Assert.Equal([true], _applied);
        second.Dispose();
        Assert.Equal([true, false], _applied);
    }

    [Fact]
    public void A_new_request_after_the_last_one_ended_turns_it_on_again()
    {
        var counter = Counter();

        counter.Acquire().Dispose();
        counter.Acquire().Dispose();

        Assert.Equal([true, false, true, false], _applied);
    }

    [Fact]
    public void The_default_does_nothing_and_never_throws()
    {
        var request = new NoScreenAwake().KeepOn();

        request.Dispose();
        request.Dispose();
    }
}
