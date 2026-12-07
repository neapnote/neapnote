namespace Neapnote.Core.Tests.Build;

/// <summary>
/// The rules with which the Release build checks THIRD_PARTY_NOTICES.md against the shipped packages, tried on a small
/// example that fits and on deliberately wrong variants of it.
/// </summary>
public class ThirdPartyNoticesRulesTests
{
    private const string Markdown = """
        # Third-Party Notices

        ## Packages

        | Package | Version | License | Copyright | Notice | Source |
        |---------|---------|---------|-----------|--------|--------|
        | `Lib.Core`, `Lib.Extra` | 1.0.0, 1.0.1 | MIT | © Someone | lib | https://example.org |
        | `Fam.*` | see build | MIT AND Apache-2.0 | © Others | bindings | https://example.org |
        | `Fam.Special.*` | 2.0.0 | Apache-2.0 | © Others | – | https://example.org |
        | Native (shipped by `Lib.Core`) | bundled | blessing | public domain | – | https://example.org |

        ## Notices

        | Notice | Title |
        |--------|-------|
        | lib | Lib |
        | bindings | Bindings |
        """;

    private const string BindingNotice = "THIRD-PARTY NOTICES\n\n#####\n# The Apache Software License, Version 2.0\n#####\n\nApache text";

    private static readonly Dictionary<string, string> Stored = new()
    {
        ["lib"] = "Lib notice\nline two\n",
        ["bindings"] = BindingNotice,
    };

    private static readonly Dictionary<string, string> NoKnownFiles = [];

    private static List<ShippedPackage> Packages() =>
    [
        new("Lib.Core", "1.0.0", "MIT", null, ["Lib notice\r\nline two   \r\n"]),
        new("Lib.Extra", "1.0.1", "MIT", null, []),
        new("Fam.One", "9.9", "MIT AND Apache-2.0", null,
            ["THIRD-PARTY NOTICES\n\n#####\n# Apache License, Version 2.0\n#####\n\nApache text"]),
        new("Fam.Special.Two", "2.0.0", "Apache-2.0", null, []),
    ];

    private static ThirdPartyNoticesResult Result(
        IReadOnlyList<ShippedPackage> packages, string? markdown = null, Dictionary<string, string>? stored = null,
        Dictionary<string, string>? known = null) =>
        ThirdPartyNoticesRules.Check(markdown ?? Markdown, stored ?? Stored, packages, known ?? NoKnownFiles);

    private static IReadOnlyList<string> Check(
        IReadOnlyList<ShippedPackage> packages, string? markdown = null, Dictionary<string, string>? stored = null,
        Dictionary<string, string>? known = null) =>
        Result(packages, markdown, stored, known).Errors;

    [Fact]
    public void A_file_that_fits_the_packages_passes()
    {
        var result = Result(Packages());

        Assert.Empty(result.Errors);
        Assert.Empty(result.VersionMismatches);
    }

    [Fact]
    public void A_package_without_a_row_fails()
    {
        var errors = Check([.. Packages(), new ShippedPackage("Other.Lib", "1.0.0", "MIT", null, [])]);

        Assert.Equal(["Other.Lib is shipped but matches no row of THIRD_PARTY_NOTICES.md."], errors);
    }

    [Fact]
    public void A_family_needs_the_dot_and_the_longest_family_wins()
    {
        var errors = Check([.. Packages(), new ShippedPackage("Family", "1.0.0", "MIT", null, [])]);

        Assert.Equal(["Family is shipped but matches no row of THIRD_PARTY_NOTICES.md."], errors);
        // Fam.Special.Two matched Fam.Special.* (Apache-2.0, version 2.0.0) and not Fam.* in the passing example.
    }

    [Fact]
    public void A_licence_other_than_the_row_says_fails()
    {
        var packages = Packages();
        packages[1] = new ShippedPackage("Lib.Extra", "1.0.1", "Apache-2.0", null, []);

        Assert.Equal(["Lib.Extra 1.0.1: the package declares Apache-2.0, its row says MIT."], Check(packages));
    }

    [Fact]
    public void A_licence_file_counts_only_when_it_is_known()
    {
        var packages = Packages();
        packages[1] = new ShippedPackage("Lib.Extra", "1.0.1", null, "The MIT License\r\n\r\nText  \r\n", []);

        Assert.Equal(["Lib.Extra 1.0.1: its licence is neither an SPDX expression nor a known licence file."], Check(packages));
        var known = new Dictionary<string, string> { [ThirdPartyNoticesRules.Hash("The MIT License\n\nText")] = "MIT" };
        Assert.Empty(Check(packages, known: known));
    }

    [Fact]
    public void A_version_not_in_the_row_is_a_mismatch_unless_the_row_says_see_build()
    {
        var packages = Packages();
        packages[0] = new ShippedPackage("Lib.Core", "1.1.0", "MIT", null, ["Lib notice\nline two"]);

        var result = Result(packages);

        Assert.Empty(result.Errors);
        Assert.Equal(["Lib.Core 1.1.0: the version is not in its row (1.0.0, 1.0.1)."], result.VersionMismatches);
    }

    [Fact]
    public void A_wrong_licence_stays_an_error_next_to_a_version_mismatch()
    {
        var packages = Packages();
        packages[0] = new ShippedPackage("Lib.Core", "1.1.0", "Apache-2.0", null, ["Lib notice\nline two"]);

        var result = Result(packages);

        Assert.Equal(["Lib.Core 1.1.0: the package declares Apache-2.0, its row says MIT."], result.Errors);
        Assert.Equal(["Lib.Core 1.1.0: the version is not in its row (1.0.0, 1.0.1)."], result.VersionMismatches);
    }

    [Fact]
    public void A_changed_notice_fails()
    {
        var packages = Packages();
        packages[0] = new ShippedPackage("Lib.Core", "1.0.0", "MIT", null, ["Lib notice\nline two\nline three"]);

        var errors = Check(packages);

        Assert.Contains("Lib.Core 1.0.0: it carries a notice that is not under third_party/notices.", errors);
        Assert.Contains("The notice lib belongs to no shipped package.", errors);
    }

    [Fact]
    public void A_notice_the_row_does_not_name_fails()
    {
        var packages = Packages();
        packages[3] = new ShippedPackage("Fam.Special.Two", "2.0.0", "Apache-2.0", null, [BindingNotice]);

        Assert.Equal(["Fam.Special.Two 2.0.0: it carries the notice bindings, its row names none."], Check(packages));
    }

    [Fact]
    public void A_row_entry_without_a_package_fails()
    {
        var packages = Packages();
        packages.RemoveAt(1);

        Assert.Equal(["The row entry Lib.Extra matches no shipped package."], Check(packages));
    }

    [Fact]
    public void Notice_files_and_the_table_of_notices_must_agree()
    {
        var stored = new Dictionary<string, string>(Stored) { ["stray"] = "x" };
        stored.Remove("lib");

        var errors = Check(Packages(), stored: stored);

        Assert.Contains("The notice lib is listed, but third_party/notices/lib.txt does not exist.", errors);
        Assert.Contains("third_party/notices/stray.txt is not in the table of notices.", errors);
    }

    [Fact]
    public void A_file_without_the_sections_fails()
    {
        var errors = Check(Packages(), markdown: "# Third-Party Notices\n");

        Assert.Contains("THIRD_PARTY_NOTICES.md has no section Packages.", errors);
        Assert.Contains("THIRD_PARTY_NOTICES.md has no section Notices.", errors);
    }
}
