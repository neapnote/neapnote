using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Core.Storage;
using Neapnote.Ui.Components;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

/// <summary>
/// Deleting the read values also removes the safety copy of the last restore and compacts the
/// database file.
/// </summary>
public class HealthDeleteCopyTests : UiTestContext
{
    private const string DeleteNote = "The safety copy from the last backup restore is deleted as well.";
    private const string OffNote = "also removes the safety copy";

    private readonly FakeHealthSource _source = new();
    private readonly FakeRestoreCopies _copies = new();
    private readonly FakeCompaction _compaction = new();

    public HealthDeleteCopyTests()
    {
        Services.AddSingleton<IHealthDataSource>(_source);
        Services.AddSingleton<IRestoreCopies>(_copies);
        Services.AddSingleton<IDatabaseCompaction>(_compaction);
        EnableHealthConnect();
    }

    private async Task<IRenderedComponent<HealthConnectPage>> RenderAsync()
    {
        await Settings.EnsureLoadedAsync();
        await Settings.SaveModulesAsync(ModuleSettings.CreateDefaults()
            .Select(m => m with { Enabled = m.Module == ModuleId.Movement }).ToList());
        _source.Granted.Add(HealthDataKind.Steps);
        await AddHealthSamplesAsync(FakeHealthSource.Steps(FakeHealthSource.Watch, new DateOnly(2026, 10, 27)));
        return Render<HealthConnectPage>();
    }

    private static Task ClickAsync(IRenderedComponent<HealthConnectPage> cut, string text) =>
        cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_confirmation_names_the_copy_only_when_there_is_one(bool exists)
    {
        _copies.Count = exists ? 1 : 0;
        var cut = await RenderAsync();

        await ClickAsync(cut, "Delete read values …");

        Assert.Equal(exists, cut.Find(".health-delete").TextContent.Contains(DeleteNote, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_the_values_removes_the_copy()
    {
        _copies.Count = 1;
        var cut = await RenderAsync();

        await ClickAsync(cut, "Delete read values …");
        await ClickAsync(cut, "Delete values");

        Assert.Equal(0, _copies.Count);
        Assert.Empty(HealthSamples.Samples);
        Assert.Equal(1, _compaction.Calls);
    }

    [Fact]
    public async Task Switching_off_and_deleting_removes_the_copy_and_the_sheet_says_so()
    {
        _copies.Count = 1;
        var cut = await RenderAsync();

        await cut.InvokeAsync(() => cut.Find(".health-switch input[role=switch]").Change(false));
        var sheet = cut.FindComponent<HealthOffSheet>();
        Assert.Contains(OffNote, sheet.Markup, StringComparison.Ordinal);
        await cut.InvokeAsync(() => sheet.FindAll("button").Single(b => b.TextContent.Trim() == "Switch off and delete values").Click());

        Assert.Equal(0, _copies.Count);
        Assert.Equal(1, _compaction.Calls);
    }

    [Fact]
    public async Task Switching_off_and_keeping_leaves_the_copy()
    {
        _copies.Count = 1;
        var cut = await RenderAsync();

        await cut.InvokeAsync(() => cut.Find(".health-switch input[role=switch]").Change(false));
        await cut.InvokeAsync(() => cut.FindComponent<HealthOffSheet>().Find("button.button--primary").Click());

        Assert.Equal(1, _copies.Count);
        Assert.Equal(0, _compaction.Calls);
    }

    [Fact]
    public async Task Without_a_copy_the_sheet_says_nothing_about_it()
    {
        var cut = await RenderAsync();

        await cut.InvokeAsync(() => cut.Find(".health-switch input[role=switch]").Change(false));

        Assert.DoesNotContain(OffNote, cut.FindComponent<HealthOffSheet>().Markup, StringComparison.Ordinal);
    }

    private sealed class FakeRestoreCopies : IRestoreCopies
    {
        public int Count { get; set; }

        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Count > 0);

        public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default)
        {
            var removed = Count;
            Count = 0;
            return Task.FromResult(removed);
        }

        public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }

    private sealed class FakeCompaction : IDatabaseCompaction
    {
        public int Calls { get; private set; }

        public Task CompactAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task CheckpointAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
