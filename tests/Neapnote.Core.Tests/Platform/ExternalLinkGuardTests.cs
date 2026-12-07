using Neapnote.Core.Platform;

namespace Neapnote.Core.Tests.Platform;

public class ExternalLinkGuardTests
{
    public static TheoryData<string> Own()
    {
        var data = new TheoryData<string> { "https://neapnote.github.io/", "mailto:neapnote@proton.me" };
        foreach (var page in ProjectSite.Pages)
        {
            data.Add("https://neapnote.github.io/" + page);
            data.Add("https://neapnote.github.io/de/" + page);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Own))]
    public void The_projects_own_addresses_pass(string address) =>
        Assert.True(ExternalLinkGuard.IsAllowed(new Uri(address)));

    [Theory]
    [InlineData("http://neapnote.github.io/")]
    [InlineData("https://NEAPNOTE.GITHUB.IO/")]
    [InlineData("https://neapnote.github.io./")]
    [InlineData("https://neapnote.github.io")]
    [InlineData("https://neapnote.github.io.example.com/")]
    [InlineData("https://example.com/neapnote.github.io")]
    [InlineData("https://user@neapnote.github.io/")]
    [InlineData("https://neapnote.github.io:8443/")]
    [InlineData("https://neapnote.github.io/?q=1")]
    [InlineData("https://neapnote.github.io/privacy#health-connect")]
    [InlineData("https://neapnote.github.io/de/%2e%2e/privacy")]
    [InlineData("https://neapnote.github.io/de/../privacy")]
    [InlineData("https://neapnote.github.io/es/privacy")]
    [InlineData("https://neapnote.github.io/report")]
    [InlineData("https://ko-fi.com/neapnote")]
    [InlineData("javascript:alert(1)")]
    [InlineData("intent://neapnote.github.io/#Intent;scheme=https;end")]
    [InlineData("file:///data/data/app.neapnote/files/neapnote.db")]
    [InlineData("content://app.neapnote.share/share/x.neapbak")]
    [InlineData("mailto:neapnote@proton.me?body=hello")]
    [InlineData("mailto:other@proton.me")]
    [InlineData("mailto:x@example.com,neapnote@proton.me")]
    [InlineData("MAILTO:neapnote@proton.me")]
    public void Anything_else_is_refused(string address)
    {
        // Some of these cannot even be built as a Uri; then they cannot reach the guard either.
        if (Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            Assert.False(ExternalLinkGuard.IsAllowed(uri));
        }
    }

    [Fact]
    public void A_relative_address_or_none_is_refused()
    {
        Assert.False(ExternalLinkGuard.IsAllowed(new Uri("privacy", UriKind.Relative)));
        Assert.False(ExternalLinkGuard.IsAllowed(null));
    }

    [Theory]
    [InlineData("neapnote.github.io", "https://neapnote.github.io/")]
    [InlineData("neapnote.github.io/de/security", "https://neapnote.github.io/de/security")]
    [InlineData("neapnote.github.io/statistics", "https://neapnote.github.io/statistics")]
    public void A_shown_address_becomes_an_allowed_web_address(string shown, string expected)
    {
        var address = ProjectSite.WebAddress(shown);

        Assert.Equal(expected, address.OriginalString);
        Assert.True(ExternalLinkGuard.IsAllowed(address));
    }

    [Fact]
    public void The_mail_address_is_allowed_and_known_as_mail()
    {
        Assert.True(ExternalLinkGuard.IsAllowed(ProjectSite.MailAddress));
        Assert.True(ExternalLinkGuard.IsMail(ProjectSite.MailAddress));
        Assert.False(ExternalLinkGuard.IsMail(ProjectSite.WebAddress(ProjectSite.Host)));
    }

    [Fact]
    public async Task The_default_service_opens_nothing()
    {
        var service = new NoExternalLinkService();

        Assert.False(service.IsAvailable);
        Assert.False(await service.OpenAsync(ProjectSite.MailAddress));
    }
}
