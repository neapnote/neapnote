using System.Globalization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Settings;
using Neapnote.Ui.Localization;
using Neapnote.Ui.Resources;

namespace Neapnote.Ui.Tests.Localization;

public class CultureServiceTests : UiTestContext
{
    private CultureService Culture => Services.GetRequiredService<CultureService>();

    [Fact]
    public async Task Follows_the_stored_language_and_announces_changes()
    {
        await Settings.EnsureLoadedAsync();
        var raised = 0;
        Culture.Changed += () => raised++;

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        await Settings.UpdatePreferencesAsync(p => p with { LargeText = true });

        Assert.Equal("de", Culture.Current.Name);
        Assert.Equal(1, raised);
    }

    [Fact]
    public async Task Localizer_uses_the_chosen_language_whatever_the_thread_culture_is()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<Strings>>();
        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        var previous = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

            Assert.Equal("Schlaf", localizer["Module_Sleep"].Value);
            Assert.Equal("en", CultureInfo.CurrentUICulture.Name);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public async Task Localizer_switches_back_without_restart()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<Strings>>();

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        Assert.Equal("Heute", localizer["Nav_Today"].Value);

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "en" });
        Assert.Equal("Today", localizer["Nav_Today"].Value);
    }

    [Fact]
    public async Task Localizer_chooses_the_plural_form_of_the_language()
    {
        var localizer = Services.GetRequiredService<IStringLocalizer<Strings>>();

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "de" });
        Assert.Equal("1 Eintrag konnte nicht gelesen werden.", localizer["History_UnreadableEntries", 1].Value);
        Assert.Equal("3 Einträge konnten nicht gelesen werden.", localizer["History_UnreadableEntries", 3].Value);

        await Settings.UpdatePreferencesAsync(p => p with { Culture = "en" });
        Assert.Equal("1 entry could not be read.", localizer["History_UnreadableEntries", 1].Value);
    }
}
