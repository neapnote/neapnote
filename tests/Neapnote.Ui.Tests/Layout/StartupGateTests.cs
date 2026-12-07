using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Neapnote.Core.Platform;
using Neapnote.Core.Settings;
using Neapnote.Core.Storage;
using Neapnote.Ui.Layout;
using Neapnote.Ui.Tests.Reminders;

namespace Neapnote.Ui.Tests.Layout;

/// <summary>Opening the database fails with a notice and never with a crash, a reset or a new key.</summary>
public class StartupGateTests : UiTestContext
{
    private const string ShellModule = "./_content/Neapnote.Ui/js/shell.js";

    private readonly ScriptedOpener _opener = new();

    public StartupGateTests() => Services.AddSingleton<IDatabaseOpener>(_opener);

    private IRenderedComponent<StartupGate> RenderGate() =>
        RenderWithRendererInfo<StartupGate>(p => p.Add(g => g.ChildContent,
            (RenderFragment)(b => b.AddMarkupContent(0, "<p id=\"app\">app</p>"))));

    [Fact]
    public void A_successful_open_shows_the_app_and_loads_the_settings()
    {
        var cut = RenderGate();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
        Assert.Empty(cut.FindAll(".startup-notice"));
        Assert.True(Settings.IsLoaded);
    }

    [Fact]
    public void The_start_removes_expired_restore_copies_once_the_database_is_open()
    {
        var copies = new CountingRestoreCopies();
        Services.AddSingleton<Neapnote.Core.Backup.IRestoreCopies>(copies);

        var cut = RenderGate();

        cut.WaitForAssertion(() => Assert.Equal(1, copies.ExpiredCalls));
    }

    [Fact]
    public void A_failed_open_leaves_the_restore_copies_alone()
    {
        var copies = new CountingRestoreCopies();
        Services.AddSingleton<Neapnote.Core.Backup.IRestoreCopies>(copies);
        _opener.Pending = new TaskCompletionSource();

        RenderGate();

        Assert.Equal(0, copies.ExpiredCalls);
    }

    [Fact]
    public void The_start_checkpoints_the_database_once_it_is_open()
    {
        var compaction = new ScriptedCompaction();
        Services.AddSingleton<IDatabaseCompaction>(compaction);

        var cut = RenderGate();

        cut.WaitForAssertion(() => Assert.Equal(1, compaction.Checkpoints));
    }

    [Fact]
    public void A_failed_open_does_not_checkpoint()
    {
        var compaction = new ScriptedCompaction();
        Services.AddSingleton<IDatabaseCompaction>(compaction);
        _opener.Pending = new TaskCompletionSource();

        RenderGate();

        Assert.Equal(0, compaction.Checkpoints);
    }

    [Fact]
    public void A_checkpoint_that_hangs_or_fails_does_not_hold_up_the_start()
    {
        var hanging = new ScriptedCompaction { Pending = new TaskCompletionSource() };
        Services.AddSingleton<IDatabaseCompaction>(hanging);

        var cut = RenderGate();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
        hanging.Pending.SetException(new IOException());
        Assert.Equal(1, hanging.Checkpoints);
    }

    private sealed class ScriptedCompaction : IDatabaseCompaction
    {
        public int Checkpoints { get; private set; }

        public TaskCompletionSource? Pending { get; init; }

        public Task CompactAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task CheckpointAsync(CancellationToken cancellationToken = default)
        {
            Checkpoints++;
            return Pending?.Task ?? Task.CompletedTask;
        }
    }

    private sealed class CountingRestoreCopies : Neapnote.Core.Backup.IRestoreCopies
    {
        public int ExpiredCalls { get; private set; }

        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<int> DeleteAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);

        public Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default)
        {
            ExpiredCalls++;
            return Task.FromResult(0);
        }
    }

    [Fact]
    public void The_loading_screen_shows_the_brand_mark_and_not_the_old_zigzag()
    {
        _opener.Pending = new TaskCompletionSource();

        var cut = RenderGate();

        var logo = cut.Find("svg.startup-logo");
        Assert.Equal("0 0 192 192", logo.GetAttribute("viewBox"));
        Assert.DoesNotContain("L204 180", logo.OuterHtml);
        Assert.Contains("#9cc3b6", logo.OuterHtml);
        Assert.Contains("#b9a6d9", logo.OuterHtml);
        Assert.NotEmpty(cut.FindAll(".startup-spinner"));
    }

    [Fact]
    public void The_start_plans_the_reminder_after_the_settings_are_loaded()
    {
        var notifications = new FakeNotifications();
        Services.AddSingleton<INotificationService>(notifications);

        var cut = RenderGate();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
        Assert.Single(notifications.Applied);
    }

    [Fact]
    public void A_key_mismatch_leaves_the_planned_reminder_untouched()
    {
        var notifications = new FakeNotifications();
        Services.AddSingleton<INotificationService>(notifications);
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.KeyMissing);

        RenderGate();

        Assert.Empty(notifications.Applied);
    }

    [Fact]
    public void A_key_mismatch_shows_a_notice_with_retry_and_a_way_to_start_over_and_not_the_app()
    {
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.KeyMissing);

        var cut = RenderGate();

        Assert.NotEmpty(cut.FindAll(".startup-notice h1"));
        Assert.Contains("nothing was deleted", cut.Find(".startup-notice p").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll("#app"));
        Assert.Equal(2, cut.FindAll("button").Count);
        Assert.False(Settings.IsLoaded);
        Assert.Equal(0, Recovery.StartFreshCalls);
    }

    [Fact]
    public void Retrying_after_a_mismatch_brings_the_app_back_when_the_key_is_back()
    {
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.KeyStoreInconsistent);
        var cut = RenderGate();

        _opener.Fail = null;
        cut.FindAll("button")[0].Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
        Assert.Equal(0, Recovery.StartFreshCalls);
    }

    [Fact]
    public void Starting_over_needs_two_steps_and_can_be_cancelled_at_each_one()
    {
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.KeyMissing);
        var cut = RenderGate();

        cut.FindAll("button")[1].Click(); // "Start over…"
        Assert.Contains("empty database", cut.Find("h1").TextContent);
        Assert.Contains(".neapbak", cut.Find("p").TextContent);
        cut.FindAll("button")[0].Click(); // Back
        Assert.Equal(2, cut.FindAll("button").Count);

        cut.FindAll("button")[1].Click();
        cut.FindAll("button")[1].Click(); // Continue
        Assert.Contains("Really", cut.Find("h1").TextContent);
        cut.FindAll("button")[0].Click(); // Cancel

        Assert.Equal(0, Recovery.StartFreshCalls);
        Assert.Empty(cut.FindAll("#app"));
    }

    [Fact]
    public void Confirming_starts_over_and_brings_the_app_up_on_the_new_database()
    {
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.KeyMissing);
        Recovery.OnStartFresh = () => _opener.Fail = null;
        var cut = RenderGate();
        cut.FindAll("button")[1].Click();
        cut.FindAll("button")[1].Click();

        cut.FindAll("button")[1].Click(); // "Start over"

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
        Assert.Equal(1, Recovery.StartFreshCalls);
    }

    [Fact]
    public void A_failed_start_over_shows_a_notice_with_retry_and_no_exception_text()
    {
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.KeyMissing);
        Recovery.FailWith = new InvalidOperationException("SENTINEL-DETAIL");
        var cut = RenderGate();
        cut.FindAll("button")[1].Click();
        cut.FindAll("button")[1].Click();

        cut.FindAll("button")[1].Click();

        Assert.NotEmpty(cut.FindAll(".startup-notice button"));
        Assert.DoesNotContain("SENTINEL-DETAIL", cut.Markup);
        Assert.Empty(cut.FindAll("#app"));
    }

    [Fact]
    public void An_unavailable_key_store_never_offers_to_start_over_and_says_so_honestly_after_three_tries()
    {
        _opener.Fail = new KeyStoreUnavailableException();
        var cut = RenderGate();
        Assert.Single(cut.FindAll("button"));
        Assert.Single(cut.FindAll(".startup-notice p"));

        cut.Find("button").Click();
        Assert.Single(cut.FindAll(".startup-notice p"));
        cut.Find("button").Click();

        Assert.Equal(2, cut.FindAll(".startup-notice p").Count);
        Assert.Contains("several times", cut.FindAll(".startup-notice p")[1].TextContent);
        Assert.Single(cut.FindAll("button"));
        Assert.Equal(0, Recovery.StartFreshCalls);
    }

    [Fact]
    public void An_unavailable_key_store_offers_a_retry_that_brings_the_app_back()
    {
        _opener.Fail = new KeyStoreUnavailableException();
        var cut = RenderGate();
        Assert.Empty(cut.FindAll("#app"));

        _opener.Fail = null;
        cut.Find("button").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
        Assert.Equal(2, _opener.Calls);
    }

    [Fact]
    public void A_newer_schema_shows_a_notice_without_retry()
    {
        _opener.Fail = new UnsupportedSchemaException(9, 1);

        var cut = RenderGate();

        Assert.NotEmpty(cut.FindAll(".startup-notice h1"));
        Assert.Empty(cut.FindAll("button"));
        Assert.Empty(cut.FindAll("#app"));
    }

    [Fact]
    public void Any_other_failure_shows_a_retry_and_the_notice_carries_no_exception_text()
    {
        _opener.Fail = new InvalidOperationException("SENTINEL-DETAIL");

        var cut = RenderGate();

        Assert.NotEmpty(cut.FindAll("button"));
        Assert.DoesNotContain("SENTINEL-DETAIL", cut.Markup);
    }

    [Fact]
    public async Task The_notice_follows_the_stored_language()
    {
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.CheckFailed);
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });

        var cut = RenderGate();

        Assert.Contains("Schlüssel", cut.Find(".startup-notice p").TextContent);
    }

    [Fact]
    public async Task The_stored_look_is_on_the_root_element_before_the_app_is_drawn()
    {
        await Settings.UpdatePreferencesAsync(p => p with
        {
            Theme = ThemeChoice.Light, Font = FontChoice.Atkinson, LargeText = true, Culture = "de", Wallpaper = WallpaperChoice.Custom,
        });
        var shell = JSInterop.SetupModule(ShellModule);
        var apply = shell.SetupVoid("apply", _ => true);

        var cut = RenderGate();

        // While the look is on its way, the dark loading screen stays.
        cut.WaitForAssertion(() => Assert.Single(shell.Invocations["apply"]));
        Assert.Empty(cut.FindAll("#app"));
        Assert.NotEmpty(cut.FindAll(".startup-spinner"));
        // The own picture comes later from ThemeHost; until then the plain background.
        Assert.Equal<object?>(new object?[] { "light", "atkinson", true, "de", "none" }, shell.Invocations["apply"][0].Arguments);

        apply.SetVoidResult();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
    }

    [Fact]
    public void A_failing_script_does_not_stop_the_start()
    {
        var shell = JSInterop.SetupModule(ShellModule);
        shell.SetupVoid("apply", _ => true).SetException(new JSException("no shell"));

        var cut = RenderGate();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
    }

    [Fact]
    public void While_the_DevHost_prerenders_the_start_goes_on_without_scripts_and_without_a_failure()
    {
        // Static rendering throws on any script call; App.razor writes the attributes into the HTML instead.
        var logs = new CapturingLoggerProvider();
        Services.AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(new Microsoft.Extensions.Logging.LoggerFactory([logs]));
        RendererInfo = new RendererInfo("Static", false);
        var shell = JSInterop.SetupModule(ShellModule);
        shell.Mode = JSRuntimeMode.Loose;

        var cut = RenderGate();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#app")));
        // Not even loaded (HostBridge's own script after the render is not the gate's business).
        Assert.DoesNotContain(JSInterop.Invocations, i => i.Arguments.Contains(ShellModule));
        Assert.Empty(shell.Invocations);
        Assert.DoesNotContain(logs.Entries, e => e.Message.Contains("appearance before the first page", StringComparison.Ordinal));
        Assert.Contains(logs.Entries, e => e.Message.StartsWith("Start ready", StringComparison.Ordinal));
    }

    [Fact]
    public void A_key_mismatch_does_not_touch_the_look()
    {
        var shell = JSInterop.SetupModule(ShellModule);
        shell.Mode = JSRuntimeMode.Loose;
        _opener.Fail = new KeyMismatchException(KeyMismatchReason.KeyMissing);

        RenderGate();

        Assert.Empty(shell.Invocations);
    }

    private sealed class ScriptedOpener : IDatabaseOpener
    {
        public Exception? Fail { get; set; }

        /// <summary>When set, opening stays pending until the source is completed.</summary>
        public TaskCompletionSource? Pending { get; set; }

        public int Calls { get; private set; }

        public Task OpenAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            if (Pending is not null)
            {
                return Pending.Task;
            }

            return Fail is null ? Task.CompletedTask : Task.FromException(Fail);
        }
    }
}
