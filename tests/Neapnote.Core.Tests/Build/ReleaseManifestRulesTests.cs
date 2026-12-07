using System.Xml.Linq;

namespace Neapnote.Core.Tests.Build;

/// <summary>
/// The rules with which the Release build checks the merged manifest and the manifest of the store bundle, tried on a
/// small manifest that fits, on deliberately wrong variants of it and on the real outputs of a build.
/// </summary>
public class ReleaseManifestRulesTests
{
    private const string Fitting = """
        <manifest xmlns:android="http://schemas.android.com/apk/res/android" package="app.neapnote"
                  android:versionCode="1" android:versionName="1.0.0">
          <uses-sdk android:minSdkVersion="26" android:targetSdkVersion="36" />
          <uses-permission android:name="android.permission.POST_NOTIFICATIONS" />
          <uses-permission android:name="android.permission.health.READ_STEPS" />
          <application>
            <provider android:name="Share" android:authorities="app.neapnote.share" android:exported="false" android:grantUriPermissions="true" />
            <provider android:name="Startup" android:authorities="app.neapnote.startup" android:exported="false" />
            <activity-alias android:name="app.neapnote.Usage" android:exported="true"
                            android:permission="android.permission.START_VIEW_PERMISSION_USAGE">
              <intent-filter><action android:name="android.intent.action.VIEW_PERMISSION_USAGE" /></intent-filter>
            </activity-alias>
          </application>
        </manifest>
        """;

    private static readonly ReleaseManifestExpectations Expected = new(
        "app.neapnote", "1.0.0", "1", "26", "36",
        ["android.permission.POST_NOTIFICATIONS", "android.permission.health.READ_STEPS"], "app.neapnote.share");

    [Fact]
    public void A_fitting_manifest_passes()
    {
        Assert.Empty(Check(Fitting));
    }

    [Fact]
    public void Internet_fails()
    {
        var errors = Check(Fitting.Replace(
            "<application>", """<uses-permission android:name="android.permission.INTERNET" /><application>"""));

        Assert.Contains(errors, e => e.Contains("android.permission.INTERNET") && e.Contains("not on the allowlist"));
    }

    [Fact]
    public void A_permission_for_sdk_23_only_is_checked_as_well()
    {
        var errors = Check(Fitting.Replace(
            "<application>", """<uses-permission-sdk-23 android:name="android.permission.ACCESS_NETWORK_STATE" /><application>"""));

        Assert.Contains(errors, e => e.Contains("android.permission.ACCESS_NETWORK_STATE"));
    }

    [Fact]
    public void Permissions_are_compared_without_regard_to_case()
    {
        Assert.Empty(Check(Fitting.Replace("health.READ_STEPS", "health.read_steps")));
    }

    [Fact]
    public void An_exported_foreign_provider_fails()
    {
        var errors = Check(Fitting.Replace(
            """android:authorities="app.neapnote.startup" android:exported="false" """,
            """android:authorities="app.neapnote.startup" android:exported="true" """));

        Assert.Contains(errors, e => e.Contains("app.neapnote.startup"));
    }

    [Fact]
    public void A_missing_share_provider_fails()
    {
        var errors = Check(Fitting.Replace("""android:grantUriPermissions="true" """, ""));

        Assert.Contains(errors, e => e.Contains("found: none"));
    }

    [Fact]
    public void An_unguarded_permission_usage_activity_fails()
    {
        var errors = Check(Fitting.Replace(
            "android:permission=\"android.permission.START_VIEW_PERMISSION_USAGE\"", ""));

        Assert.Contains(errors, e => e.Contains("app.neapnote.Usage") && e.Contains("without android:permission"));
    }

    [Fact]
    public void A_missing_permission_usage_activity_fails()
    {
        var errors = Check(Fitting.Replace("android.intent.action.VIEW_PERMISSION_USAGE", "android.intent.action.MAIN"));

        Assert.Contains(errors, e => e.Contains("no activity handles VIEW_PERMISSION_USAGE"));
    }

    [Theory]
    [InlineData("android:targetSdkVersion=\"36\"", "android:targetSdkVersion=\"35\"", "targetSdkVersion")]
    [InlineData("android:minSdkVersion=\"26\"", "android:minSdkVersion=\"24\"", "minSdkVersion")]
    [InlineData("android:versionName=\"1.0.0\"", "android:versionName=\"0.1.0\"", "versionName")]
    [InlineData("android:versionCode=\"1\"", "android:versionCode=\"2\"", "versionCode")]
    [InlineData("package=\"app.neapnote\"", "package=\"app.other\"", "package")]
    public void A_wrong_identity_or_sdk_fails(string fitting, string wrong, string what)
    {
        var errors = Check(Fitting.Replace(fitting, wrong));

        Assert.Contains(errors, e => e.StartsWith(what + " is", StringComparison.Ordinal));
    }

    [Fact]
    public void Something_else_than_a_manifest_fails()
    {
        Assert.NotEmpty(ReleaseManifestRules.Check(XDocument.Parse("<resources />"), Expected));
    }

    /// <summary>The merged manifest of a Release build and what bundletool prints from the bundle, against the app's allowlist.</summary>
    [Theory]
    [InlineData("merged-AndroidManifest.xml")]
    [InlineData("bundle-AndroidManifest.xml")]
    public void The_real_manifests_of_a_release_build_pass(string file)
    {
        var manifest = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Build", "Fixtures", file));
        var expected = new ReleaseManifestExpectations(
            "app.neapnote", "1.0.0", "1", "26", "36", AppAllowlist(), "app.neapnote.share");

        Assert.Empty(ReleaseManifestRules.Check(manifest, expected));
        Assert.DoesNotContain("android.permission.INTERNET", ReleaseManifestRules.Permissions(manifest));
    }

    [Fact]
    public void The_real_bundle_manifest_with_internet_fails()
    {
        var manifest = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Build", "Fixtures", "bundle-AndroidManifest.xml"));
        XNamespace android = "http://schemas.android.com/apk/res/android";
        manifest.Root!.AddFirst(new XElement("uses-permission", new XAttribute(android + "name", "android.permission.INTERNET")));
        var expected = new ReleaseManifestExpectations(
            "app.neapnote", "1.0.0", "1", "26", "36", AppAllowlist(), "app.neapnote.share");

        Assert.Contains(ReleaseManifestRules.Check(manifest, expected), e => e.Contains("android.permission.INTERNET"));
    }

    /// <summary>The ReleaseAllowedPermission items of the app project, with its ApplicationId filled in.</summary>
    private static List<string> AppAllowlist()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Neapnote.slnx")))
        {
            dir = dir.Parent;
        }

        var project = XDocument.Load(Path.Combine(dir!.FullName, "src", "Neapnote.App", "Neapnote.App.csproj"));
        return project.Descendants("ReleaseAllowedPermission")
            .Select(e => ((string)e.Attribute("Include")!).Replace("$(ApplicationId)", "app.neapnote", StringComparison.Ordinal))
            .ToList();
    }

    private static List<string> Check(string xml) => ReleaseManifestRules.Check(XDocument.Parse(xml), Expected);
}
