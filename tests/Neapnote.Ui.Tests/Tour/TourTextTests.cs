using System.Globalization;
using System.Resources;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Neapnote.Core.Modules;
using Neapnote.Core.Platform;
using Neapnote.Ui.Pages;
using Neapnote.Ui.Resources;
using Neapnote.Ui.Tour;

namespace Neapnote.Ui.Tests.Tour;

/// <summary>The tour (and the module hint of the onboarding) against the app it describes: names of areas and rows as they read there, targets that exist.</summary>
public class TourTextTests : UiTestContext
{
    private static readonly ResourceManager Resources = new(typeof(Strings).FullName!, typeof(Strings).Assembly);

    public static TheoryData<string> Cultures => new(UiCultures.Supported);

    /// <summary>The text of the tour and the keys of the names it says, joined to one path by " > ".</summary>
    private static readonly (string Text, string[] Path)[] Names =
    [
        ("Tour_AreasText", ["Nav_Today"]),
        ("Tour_AreasText", ["Nav_History"]),
        ("Tour_AreasText", ["Nav_Analysis"]),
        ("Tour_AreasText", ["Nav_Settings"]),
        ("Tour_CardText", ["Module_Energy"]),
        ("Tour_CardText", ["Module_Sleep"]),
        ("Onboarding_ModulesHint", ["Module_Energy"]),
        ("Onboarding_ModulesHint", ["Module_Sleep"]),
        ("Onboarding_ModulesHint", ["Module_Strain"]),
        ("Onboarding_ModulesHint", ["Module_Crash"]),
        ("Tour_HelpText", ["Nav_Settings", "Settings_Explanations"]),
        ("Tour_AnalysisText", ["CrashReview_Title"]),
        ("Tour_AnalysisText", ["AnalysisMethod_Title"]),
        ("Tour_ModulesText", ["Nav_Settings", "Settings_Modules"]),
        ("Tour_ModulesText", ["Nav_Today"]),
        ("Tour_ReportText", ["Nav_Settings", "Settings_Report"]),
        ("Tour_HealthText", ["Health_Title"]),
        ("Tour_AppearanceText", ["Settings_Help"]),
    ];

    [Theory]
    [MemberData(nameof(Cultures))]
    public void The_texts_name_areas_and_rows_as_the_app_does(string culture)
    {
        var info = culture == UiCultures.Default ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture);

        // A name inside a sentence may be lower case ("well-being").
        var wrong = Names
            .Select(n => (n.Text, Name: string.Join(" > ", n.Path.Select(key => Resources.GetString(key, info)))))
            .Where(n => !Resources.GetString(n.Text, info)!.Contains(n.Name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Empty(wrong);
    }

    [Fact]
    public async Task Every_settings_target_is_on_the_settings_page()
    {
        Services.AddSingleton<IHealthDataSource>(new FakeHealthSource());
        await Settings.EnsureLoadedAsync();

        var cut = Render<SettingsPage>();

        var targets = TourPlan.For(TourKind.Detailed, [ModuleId.Energy], healthConnect: true)
            .Where(s => s.Route == "settings").Select(s => s.Target).ToList();
        Assert.Equal(4, targets.Count);
        Assert.All(targets, target => Assert.Single(cut.FindAll(target)));
    }
}
