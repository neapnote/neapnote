using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Neapnote.Ui.Reminders;

namespace Neapnote.Ui.Tests.Reminders;

public class ReminderTextsTests
{
    private static readonly IStringLocalizerFactory Factory = new ServiceCollection()
        .AddLogging()
        .AddLocalization()
        .BuildServiceProvider()
        .GetRequiredService<IStringLocalizerFactory>();

    private const string German = "Wenn du magst, kannst du den heutigen Tag festhalten.";
    private const string English = "If you like, you can record today.";

    [Theory]
    [InlineData("de", "en", German)]
    [InlineData("en", "de", English)]
    [InlineData(null, "de-AT", German)]
    [InlineData(null, "fr", English)]
    [InlineData("fr", "de", German)]
    public void The_text_follows_the_stored_language_then_the_device(string? stored, string system, string expected)
    {
        var texts = ReminderTexts.Resolve(Factory, stored, CultureInfo.GetCultureInfo(system));

        Assert.Equal(expected, texts.Text);
        Assert.Equal("neapnote", texts.Title);
    }

    [Fact]
    public void The_thread_culture_neither_matters_nor_changes()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");

            var texts = ReminderTexts.Resolve(Factory, "de", CultureInfo.GetCultureInfo("en"));

            Assert.Equal(German, texts.Text);
            Assert.Equal("en", CultureInfo.CurrentUICulture.Name);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
