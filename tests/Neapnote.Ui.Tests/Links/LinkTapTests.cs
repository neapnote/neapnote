using Neapnote.Core.Platform;
using Neapnote.Ui.Links;

namespace Neapnote.Ui.Tests.Links;

public class LinkTapTests
{
    private sealed class HeldLinks : IExternalLinkService
    {
        public TaskCompletionSource<bool> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Calls { get; private set; }

        public bool IsAvailable => true;

        public Task<bool> OpenAsync(Uri address, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Result.Task;
        }
    }

    private sealed class NoClipboard : IClipboardService
    {
        public bool IsSupported => false;

        public Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<bool> CopySensitiveAsync(string text, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    [Fact]
    public async Task A_second_tap_while_the_first_is_on_its_way_does_nothing()
    {
        var links = new HeldLinks();
        var tap = new LinkTap(new LinkOpener(links, new NoClipboard()));

        var first = tap.OpenAsync("neapnote.github.io", mail: false);
        await tap.OpenAsync("neapnote.github.io", mail: false);
        links.Result.SetResult(false);
        await first.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, links.Calls);
        Assert.Equal(LinkOutcome.NotOpened, tap.Outcome);
    }

    [Fact]
    public async Task A_failed_open_frees_the_link_for_the_next_tap()
    {
        var links = new HeldLinks();
        links.Result.SetException(new InvalidOperationException());
        var tap = new LinkTap(new LinkOpener(links, new NoClipboard()));

        await Assert.ThrowsAsync<InvalidOperationException>(() => tap.OpenAsync("neapnote.github.io", mail: false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => tap.OpenAsync("neapnote.github.io", mail: false));

        Assert.Equal(2, links.Calls);
    }
}
