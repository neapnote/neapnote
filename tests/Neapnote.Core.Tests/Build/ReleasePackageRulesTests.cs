using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Neapnote.Core.Tests.Build;

/// <summary>
/// The rules with which the Release build checks the finished store bundle, tried on a small bundle that fits and on
/// deliberately wrong variants of it.
/// </summary>
public class ReleasePackageRulesTests
{
    /// <summary>A made-up commit id whose first eight digits repeat, so a compressed block can build it from a match.</summary>
    private const string Commit = "abababab0123456789abcdef0123456789abcdef";

    private static readonly string[] Abis = ["arm64-v8a", "x86_64"];
    private const string BuildRoot = "/home/someone/src/neapnote";
    private static readonly string[] Forbidden = [BuildRoot];
    private static readonly string[] Commits = [Commit, "1111111111111111111111111111111111111111"];

    private const string R8Report = "BUNDLE-METADATA/com.android.tools/r8.json";

    /// <summary>Shaped like the report R8 9.4 wrote for version 1.0.1, with its numbers.</summary>
    private const string FittingR8Report =
        "{\"options\":{\"isObfuscationEnabled\":true},\"dexFiles\":[{\"sizeInBytes\":7520752}],"
        + "\"stats\":{\"noObfuscationPercentage\":72.55,\"noOptimizationPercentage\":50.37,\"noShrinkingPercentage\":48.41},"
        + "\"version\":\"9.4.17\"}";

    [Fact]
    public void A_fitting_bundle_passes()
    {
        var scan = Check(Fitting());

        Assert.Empty(scan.Errors);
        Assert.Equal(2, scan.Assemblies);
        Assert.Equal(3, scan.NativeLibraries);
        Assert.Equal(27.45, scan.Obfuscated!.Value, 6);
        Assert.Equal(49.63, scan.Optimized!.Value, 6);
        Assert.Equal(51.59, scan.Shrunk!.Value, 6);
    }

    [Fact]
    public void Exactly_the_minimum_passes()
    {
        var scan = Check(Fitting().With(R8Report, Stats("75", "75.0", "7.5e1")));

        Assert.Empty(scan.Errors);
        Assert.Equal(25, scan.Obfuscated);
        Assert.Equal(25, scan.Optimized);
        Assert.Equal(25, scan.Shrunk);
    }

    [Theory]
    [InlineData("75.01", "50", "50", "obfuscated 24 %")]
    [InlineData("50", "75.01", "50", "optimized 24 %")]
    [InlineData("50", "50", "75.01", "shrunk 24 %")]
    public void Less_than_the_minimum_fails(string noObfuscation, string noOptimization, string noShrinking, string shown)
    {
        var scan = Check(Fitting().With(R8Report, Stats(noObfuscation, noOptimization, noShrinking)));

        var error = Assert.Single(scan.Errors);
        Assert.StartsWith(R8Report, error, StringComparison.Ordinal);
        Assert.Contains("R8 " + shown, error, StringComparison.Ordinal);
        Assert.Contains("25 %", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_report_written_in_another_order_and_over_several_lines_passes()
    {
        var report = "{\n  \"stats\" : {\n    \"noShrinkingPercentage\" : 40,\n    \"noObfuscationPercentage\" : 70.5,\n"
            + "    \"noOptimizationPercentage\" : 60\n  },\n  \"version\" : \"9.4.17\"\n}";

        var scan = Check(Fitting().With(R8Report, Ascii(report)));

        Assert.Empty(scan.Errors);
        Assert.Equal(29.5, scan.Obfuscated);
        Assert.Equal(40, scan.Optimized);
        Assert.Equal(60, scan.Shrunk);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"stats\":{}}")]
    [InlineData("{\"stats\":{\"noObfuscationPercentage\":\"72.55\"}}")]
    [InlineData("{\"noObfuscationPercentage\":1,\"noOptimizationPercentage\":1,\"noShrinkingPercentage\":1}")]
    public void A_report_without_readable_stats_fails_for_each_value(string report)
    {
        var scan = Check(Fitting().With(R8Report, Ascii(report)));

        Assert.Equal(3, scan.Errors.Count);
        Assert.All(scan.Errors, e => Assert.Contains("no readable stats.no", e, StringComparison.Ordinal));
        Assert.Null(scan.Obfuscated);
    }

    [Theory]
    [InlineData("100.5")]
    [InlineData("-1")]
    public void A_value_outside_0_to_100_fails(string noObfuscation)
    {
        var scan = Check(Fitting().With(R8Report, Stats(noObfuscation, "50", "50")));

        var error = Assert.Single(scan.Errors);
        Assert.Contains("stats.noObfuscationPercentage", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_bundle_without_the_r8_report_fails_only_once()
    {
        var files = Fitting();
        files.Remove(R8Report);

        var scan = Check(files);

        var error = Assert.Single(scan.Errors);
        Assert.Contains(R8Report, error, StringComparison.Ordinal);
        Assert.Null(scan.Obfuscated);
    }

    [Fact]
    public void Shares_are_read_and_shown_alike_on_a_german_machine()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            var scan = Check(Fitting());

            Assert.Empty(scan.Errors);
            Assert.Equal(27.45, scan.Obfuscated!.Value, 6);
            Assert.Equal("27 %", ReleasePackageRules.FormatPercentage(scan.Obfuscated.Value));
            Assert.Equal("49 %", ReleasePackageRules.FormatPercentage(49.99));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData("META-INF/CERT.RSA")]
    [InlineData("META-INF/ANDROIDD.SF")]
    [InlineData("META-INF/KEY.EC")]
    public void A_signature_fails(string name)
    {
        var scan = Check(Fitting().With(name, [1, 2, 3]));

        Assert.Contains(scan.Errors, e => e.StartsWith(name, StringComparison.Ordinal) && e.Contains("signed"));
    }

    [Fact]
    public void A_library_aligned_for_4_kb_pages_fails()
    {
        var scan = Check(Fitting().With("base/lib/x86_64/libold.so", Elf(0x4000, 0x1000)));

        Assert.Contains(scan.Errors, e => e.StartsWith("base/lib/x86_64/libold.so", StringComparison.Ordinal) && e.Contains("4096"));
    }

    [Fact]
    public void A_32_bit_library_fails()
    {
        var elf = Elf(0x4000);
        elf[4] = 1;

        var scan = Check(Fitting().With("base/lib/x86_64/lib32.so", elf));

        Assert.Contains(scan.Errors, e => e.Contains("not a 64-bit"));
    }

    [Fact]
    public void A_missing_or_extra_abi_fails()
    {
        var files = Fitting();
        files.Remove("base/lib/x86_64/libmain.so");
        files.Remove("base/lib/x86_64/libassembly-store.so");
        files["base/lib/armeabi-v7a/libmain.so"] = Elf(0x4000);

        var scan = Check(files);

        Assert.Contains(scan.Errors, e => e.Contains("no native libraries for x86_64"));
        Assert.Contains(scan.Errors, e => e.Contains("unexpected ABI: armeabi-v7a"));
    }

    [Fact]
    public void An_abi_without_an_assembly_store_fails()
    {
        var files = Fitting();
        files.Remove("base/lib/x86_64/libassembly-store.so");

        var scan = Check(files);

        Assert.Equal(["no assembly store for x86_64, so its assemblies could not be searched."], scan.Errors);
    }

    [Fact]
    public void A_bundle_without_java_resources_fails()
    {
        var files = Fitting();
        files.Remove("base/root/META-INF/androidx.core_core.version");

        Assert.Contains(Check(files).Errors, e => e.Contains("-t:Rebuild"));
    }

    [Theory]
    [InlineData("BUNDLE-METADATA/com.android.tools.build.obfuscation/proguard.map")]
    [InlineData("BUNDLE-METADATA/com.android.tools/r8.json")]
    public void A_bundle_without_r8_metadata_fails(string name)
    {
        var files = Fitting();
        files.Remove(name);

        Assert.Contains(Check(files).Errors, e => e.Contains(name) && e.Contains("R8"));
    }

    [Fact]
    public void A_commit_id_in_plain_text_fails()
    {
        var scan = Check(Fitting().With("base/root/version.txt", Ascii("1.0.0+" + Commit)));

        Assert.Contains(scan.Errors, e => e.StartsWith("base/root/version.txt", StringComparison.Ordinal) && e.Contains(Commit));
    }

    [Fact]
    public void A_short_commit_id_after_a_plus_fails()
    {
        var scan = Check(Fitting().With("base/root/version.txt", Ascii("1.0.0+abababab0")));

        Assert.Contains(scan.Errors, e => e.Contains("abababab0"));
    }

    [Fact]
    public void A_foreign_commit_id_passes()
    {
        Assert.Empty(Check(Fitting().With("base/root/runtime.txt", Ascii("10.0.1+" + new string('c', 40)))).Errors);
    }

    [Fact]
    public void A_commit_id_in_a_deflated_entry_fails()
    {
        var text = string.Concat(Enumerable.Repeat("padding ", 200)) + Commit;

        var scan = Check(Fitting().With("base/dex/classes.dex", Ascii(text)), CompressionLevel.Optimal);

        Assert.Contains(scan.Errors, e => e.Contains(Commit));
    }

    [Fact]
    public void A_commit_id_inside_a_compressed_assembly_fails()
    {
        // Built partly by a match, so it never stands as one piece in the compressed bytes.
        var store = Concat(Ascii("store"), CompressedAssembly(AssemblyWithCommit()));
        Assert.Equal(-1, ReleasePackageRules.IndexOf(store, Ascii(Commit), 0));

        var scan = Check(Fitting().With("base/lib/arm64-v8a/libassembly-store.so", ElfWith(store)));

        Assert.Contains(scan.Errors, e => e.Contains("(assembly at") && e.Contains(Commit));
    }

    [Fact]
    public void A_broken_compressed_assembly_fails()
    {
        var broken = CompressedAssembly(AssemblyWithCommit());
        Array.Resize(ref broken, broken.Length - 10);

        var scan = Check(Fitting().With("base/lib/arm64-v8a/libassembly-store.so", ElfWith(broken)));

        Assert.Contains(scan.Errors, e => e.Contains("cannot be read"));
    }

    [Theory]
    [InlineData(BuildRoot)]
    [InlineData("Neapnote.DevTools.dll")]
    [InlineData("Neapnote.DevTools\0")]
    public void A_forbidden_text_fails_in_utf8_and_utf16(string text)
    {
        var utf8 = Check(Fitting().With("base/root/a.txt", Encoding.UTF8.GetBytes("x " + text + " y")));
        var utf16 = Check(Fitting().With("base/root/b.txt", Encoding.Unicode.GetBytes("x " + text + " y")));

        var shown = text.Replace("\0", "\\0", StringComparison.Ordinal);
        Assert.Contains(utf8.Errors, e => e.Contains(shown));
        Assert.Contains(utf16.Errors, e => e.Contains(shown));
    }

    [Fact]
    public void A_reference_to_dev_tools_inside_an_assembly_fails()
    {
        var assembly = Ascii("MZ metadata\0Neapnote.Ui\0Neapnote.DevTools\0System.Runtime\0");
        var store = Concat(Ascii("store"), CompressedAssembly(assembly));

        var scan = Check(Fitting().With("base/lib/arm64-v8a/libassembly-store.so", ElfWith(store)));

        Assert.Contains(scan.Errors, e => e.Contains("(assembly at") && e.Contains("Neapnote.DevTools\\0"));
    }

    [Fact]
    public void Text_that_only_mentions_dev_tools_passes()
    {
        var notices = Ascii("Test-only packages are not shipped; neither is `Neapnote.DevTools` (sample data).");

        Assert.Empty(Check(Fitting().With("base/assets/THIRD_PARTY_NOTICES.md", notices)).Errors);
    }

    [Fact]
    public void Source_link_data_fails()
    {
        var scan = Check(Fitting().With("base/root/Neapnote.Ui.sourcelink.json", Ascii("{}")));

        Assert.Contains(scan.Errors, e => e.Contains("Source Link"));
    }

    [Fact]
    public void The_magic_of_a_compressed_assembly_outside_the_store_is_ignored()
    {
        // The runtime that decompresses the assemblies names the magic itself.
        var runtime = ElfWith(Concat(Ascii("XALZ"), BitConverter.GetBytes(7), BitConverter.GetBytes(-1)));

        Assert.Empty(Check(Fitting().With("base/lib/arm64-v8a/libmonodroid.so", runtime)).Errors);
    }

    [Fact]
    public void A_store_without_compressed_assemblies_fails()
    {
        var scan = Check(Fitting().With("base/lib/arm64-v8a/libassembly-store.so", ElfWith(Ascii("MZ raw"))));

        Assert.Contains(scan.Errors, e => e.Contains("no compressed assembly found"));
    }

    [Fact]
    public void A_forbidden_text_in_a_gzip_entry_fails()
    {
        using var gz = new MemoryStream();
        using (var gzip = new GZipStream(gz, CompressionLevel.Optimal))
        {
            gzip.Write(Ascii("at " + BuildRoot + "/src/app.js"));
        }

        var scan = Check(Fitting().With("base/assets/wwwroot/app.js.gz", gz.ToArray()));

        Assert.Contains(scan.Errors, e => e.StartsWith("base/assets/wwwroot/app.js.gz", StringComparison.Ordinal) && e.Contains(BuildRoot));
    }

    [Theory]
    [InlineData("base/assets/wwwroot/app.css.br")]
    [InlineData("base/root/inner.jar")]
    public void A_nested_archive_fails(string name)
    {
        var scan = Check(Fitting().With(name, [1, 2, 3, 4]));

        Assert.Contains(scan.Errors, e => e.StartsWith(name, StringComparison.Ordinal) && e.Contains("nested archive"));
    }

    [Fact]
    public void A_zip_under_another_name_fails()
    {
        var scan = Check(Fitting().With("base/assets/data.bin", [(byte)'P', (byte)'K', 3, 4, 0, 0]));

        Assert.Contains(scan.Errors, e => e.Contains("nested zip"));
    }

    [Fact]
    public void Lz4_decodes_literals_and_overlapping_matches()
    {
        // "ab", then a match of 8 at distance 2, then the literal "!".
        byte[] block = [0x24, (byte)'a', (byte)'b', 2, 0, 0x10, (byte)'!'];

        var (output, end) = ReleasePackageRules.DecodeLz4Block(block, 0, 11);

        Assert.Equal("ababababab!", Encoding.ASCII.GetString(output));
        Assert.Equal(block.Length, end);
    }

    [Theory]
    [InlineData(new byte[] { 0x50, (byte)'a' }, 5)]                      // ends inside its literals
    [InlineData(new byte[] { 0x14, (byte)'a', 9, 0 }, 20)]                // match before the start of the output
    [InlineData(new byte[] { 0x14, (byte)'a', 1 }, 20)]                   // ends inside the offset
    [InlineData(new byte[] { 0x1F, (byte)'a', 1, 0, 255, 255, 255 }, 20)] // ends inside a length
    [InlineData(new byte[] { 0x10, (byte)'a', 1, 0, 0x50, 1, 2, 3, 4, 5 }, 6)] // longer than its stated size
    public void Lz4_rejects_a_broken_block(byte[] block, int size)
    {
        Assert.Throws<InvalidDataException>(() => ReleasePackageRules.DecodeLz4Block(block, 0, size));
    }

    private static ReleasePackageScan Check(Dictionary<string, byte[]> files, CompressionLevel level = CompressionLevel.NoCompression)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in files)
            {
                using var entry = zip.CreateEntry(name, level).Open();
                entry.Write(content);
            }
        }

        stream.Position = 0;
        return ReleasePackageRules.Check(stream, Abis, Forbidden, Commits);
    }

    private static Dictionary<string, byte[]> Fitting() => new()
    {
        ["BundleConfig.pb"] = [8, 1],
        ["BUNDLE-METADATA/com.android.tools.build.obfuscation/proguard.map"] = Ascii("a.B -> a.B:\n"),
        [R8Report] = Ascii(FittingR8Report),
        ["base/manifest/AndroidManifest.xml"] = Ascii("manifest"),
        ["base/dex/classes.dex"] = Ascii("dex\n035"),
        ["base/root/META-INF/androidx.core_core.version"] = Ascii("1.16.0"),
        ["base/lib/arm64-v8a/libassembly-store.so"] = ElfWith(Concat(Ascii("store"), CompressedAssembly(Ascii("MZ clean assembly")))),
        ["base/lib/x86_64/libassembly-store.so"] = ElfWith(Concat(Ascii("store"), CompressedAssembly(Ascii("MZ other assembly")))),
        ["base/lib/x86_64/libmain.so"] = Elf(0x4000, 0x10000),
    };

    /// <summary>"MZ+abababab0123…": the commit, its first eight digits made by a match of the "ab" before.</summary>
    private static byte[] AssemblyWithCommit() => Ascii("MZ+" + Commit);

    /// <summary>An LZ4 block for <see cref="AssemblyWithCommit"/> with the "XALZ" header of .NET for Android.</summary>
    private static byte[] CompressedAssembly(byte[] assembly)
    {
        byte[] block;
        if (assembly.Length > 3 && Encoding.ASCII.GetString(assembly).StartsWith("MZ+abababab", StringComparison.Ordinal))
        {
            var rest = assembly[11..];
            block = Concat(
                [0x52, (byte)'M', (byte)'Z', (byte)'+', (byte)'a', (byte)'b', 2, 0], // 5 literals, match of 6 at distance 2
                [0xF0, (byte)(rest.Length - 15)], rest);                              // the remaining literals
        }
        else
        {
            block = Concat([0xF0, (byte)(assembly.Length - 15)], assembly);
        }

        return Concat(Ascii("XALZ"), BitConverter.GetBytes(0), BitConverter.GetBytes(assembly.Length), block);
    }

    /// <summary>A 64-bit ELF header with one LOAD segment per given alignment.</summary>
    private static byte[] Elf(params long[] alignments)
    {
        var elf = new byte[64 + (56 * alignments.Length)];
        elf[0] = 0x7F;
        elf[1] = (byte)'E';
        elf[2] = (byte)'L';
        elf[3] = (byte)'F';
        elf[4] = 2;
        elf[5] = 1;
        BitConverter.GetBytes(64L).CopyTo(elf, 0x20);
        BitConverter.GetBytes((ushort)56).CopyTo(elf, 0x36);
        BitConverter.GetBytes((ushort)alignments.Length).CopyTo(elf, 0x38);
        for (var i = 0; i < alignments.Length; i++)
        {
            BitConverter.GetBytes(1u).CopyTo(elf, 64 + (56 * i));
            BitConverter.GetBytes(alignments[i]).CopyTo(elf, 64 + (56 * i) + 0x30);
        }

        return elf;
    }

    private static byte[] ElfWith(byte[] payload) => Concat(Elf(0x4000), payload);

    private static byte[] Stats(string noObfuscation, string noOptimization, string noShrinking) =>
        Ascii("{\"stats\":{\"noObfuscationPercentage\":" + noObfuscation + ",\"noOptimizationPercentage\":" + noOptimization
            + ",\"noShrinkingPercentage\":" + noShrinking + "}}");

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
}

internal static class BundleFiles
{
    public static Dictionary<string, byte[]> With(this Dictionary<string, byte[]> files, string name, byte[] content)
    {
        files[name] = content;
        return files;
    }
}
