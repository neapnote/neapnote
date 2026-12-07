using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;
using Neapnote.Ui.Pages;

namespace Neapnote.Ui.Tests.Pages;

public class SettingsHubTests : UiTestContext
{
    [Fact]
    public async Task The_hub_groups_its_links_under_titles_in_order_of_use()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<SettingsPage>();

        Assert.Equal(
            ["settings/modules", "settings/tags", "report", "settings/backup", "settings/advanced", "settings/explanations", "onboarding", "settings/about"],
            cut.FindAll("a.list-row").Select(a => a.GetAttribute("href")));
        Assert.Equal(
            ["Tracking", "Data", "Language and appearance", "Help"],
            cut.FindAll("h2.group-title").Select(h => h.TextContent));
        // Every link sits in a titled group.
        Assert.All(cut.FindAll("a.list-row"), a => Assert.NotNull(a.Closest("section.settings-group")));
    }

    [Fact]
    public async Task The_hub_does_not_list_the_modules_itself()
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<SettingsPage>();

        Assert.Empty(cut.FindAll(".module-list"));
    }

    [Theory]
    [InlineData(typeof(ModulesSettingsPage))]
    [InlineData(typeof(TagsPage))]
    [InlineData(typeof(ExplanationsPage))]
    [InlineData(typeof(AdvancedSettingsPage))]
    [InlineData(typeof(BackupPage))]
    public async Task Every_sub_page_has_a_back_link_to_the_hub(Type page)
    {
        await Settings.EnsureLoadedAsync();

        var cut = Render<DynamicComponent>(p => p.Add(c => c.Type, page));

        var back = cut.FindAll("a.button--quiet").First();
        Assert.Equal("settings", back.GetAttribute("href"));
        Assert.Contains("Back", back.TextContent);
    }

    [Fact]
    public async Task Backup_is_reached_from_the_hub_and_leads_back_there()
    {
        await Settings.EnsureLoadedAsync();

        var advanced = Render<AdvancedSettingsPage>();
        Assert.DoesNotContain("settings/backup", advanced.FindAll("a.list-row").Select(a => a.GetAttribute("href")));

        var backup = Render<BackupPage>();
        Assert.Equal("settings", backup.FindAll("a.button--quiet").First().GetAttribute("href"));
    }

    [Fact]
    public async Task The_health_connect_status_follows_a_language_change_on_the_hub()
    {
        var source = new FakeHealthSource();
        source.Granted.Add(HealthDataKind.Steps);
        Services.AddSingleton<IHealthDataSource>(source);
        EnableHealthConnect();
        await Settings.EnsureLoadedAsync();
        var cut = Render<SettingsPage>();
        string Status() => cut.Find("a[href=\"settings/health\"] .choice-note").TextContent;
        cut.WaitForAssertion(() => Assert.Equal("Connected", Status()));

        cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains("Deutsch", StringComparison.Ordinal)).Click();

        cut.WaitForAssertion(() => Assert.Equal("Verbunden", Status()));
    }
}
