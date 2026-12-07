using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Backup;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Data.Backup;

namespace Neapnote.Data.Tests.Backup;

/// <summary>
/// A fixed v1 file, written once and committed. Files written by the current code cannot reveal format drift,
/// because writer and reader would change together; this one can. Never regenerate it to make a test pass: a format
/// change needs a new container version and a second fixture, and the old one must keep reading.
/// </summary>
public class GoldenFileTests
{
    internal const string Passphrase = "golden-file-passphrase-v1";
    private const string FileName = "golden-v1.neapbak";
    private const string TagId = "c:0123456789abcdef0123456789abcdef";

    private static readonly DateTimeOffset Created = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);

    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Backup", "Golden", FileName);

    [Fact]
    public async Task Golden_v1_file_is_still_readable_and_has_the_expected_content()
    {
        var file = await File.ReadAllBytesAsync(FixturePath);
        var backup = new BackupFile(NullLogger<BackupFile>.Instance);

        var data = BackupValidator.Validate(await backup.ReadAsync(file, Passphrase));

        Assert.Equal(Created, data.CreatedUtc);
        Assert.Equal(3, data.Entries.Count);

        var hydration = Assert.IsType<HydrationPayload>(data.Entries.Single(e => e.Module == ModuleId.Hydration).Payload);
        Assert.True(hydration.FluidSufficient);
        Assert.True(hydration.SaltSufficient); // migrated from payload version 1

        var symptoms = Assert.IsType<SymptomsPayload>(data.Entries.Single(e => e.Module == ModuleId.Symptoms).Payload);
        var item = Assert.Single(symptoms.Items!);
        Assert.Equal(TagId, item.TagId);
        Assert.Equal(4, item.Intensity);

        var crash = data.Entries.Single(e => e.Module == ModuleId.Crash);
        Assert.Equal(new DateOnly(2026, 10, 30), crash.Day);
        var crashPayload = Assert.IsType<CrashPayload>(crash.Payload);
        Assert.Equal(new DateTimeOffset(2026, 10, 30, 18, 30, 0, TimeSpan.Zero), crashPayload.StartUtc);
        Assert.Null(crashPayload.EndUtc);
        Assert.Equal(7, crashPayload.Severity);

        Assert.Equal(["app.customTags", "app.preferences"], data.Settings.Keys.Order());
        Assert.Contains("Kribbeln in den Händen", data.Settings["app.customTags"]);
        Assert.Empty(data.HealthSamples);
    }

    [Fact]
    public void Golden_file_header_is_container_v1_pbkdf2_with_100000_iterations()
    {
        var file = File.ReadAllBytes(FixturePath);

        Assert.Equal("NPBK"u8.ToArray(), file[..4]);
        Assert.Equal(1, file[4]);
        Assert.Equal(1, file[5]);
        Assert.Equal(100_000, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(6)));
    }

    /// <summary>
    /// Run once with <c>NEAPNOTE_WRITE_GOLDEN=&lt;path&gt;</c> to create the fixture. Does nothing otherwise.
    /// </summary>
    [Fact]
    public async Task Fixture_generator()
    {
        var target = Environment.GetEnvironmentVariable("NEAPNOTE_WRITE_GOLDEN");
        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        var content = new BackupContent(
            BackupFormat.DocumentVersion,
            "golden",
            Created,
            [
                new BackupEntry(Guid.Parse("11111111-1111-4111-8111-111111111111"), "2026-10-29", "hydration",
                    Created.AddDays(-4), Created.AddDays(-4), 1, JsonNode.Parse("""{"sufficient":true}""")),
                new BackupEntry(Guid.Parse("22222222-2222-4222-8222-222222222222"), "2026-10-31", "symptoms",
                    Created.AddDays(-2), Created.AddDays(-2), 1,
                    JsonNode.Parse($$"""{"items":[{"tagId":"{{TagId}}","intensity":4}]}""")),
                new BackupEntry(Guid.Parse("33333333-3333-4333-8333-333333333333"), "2026-10-30", "crash",
                    Created.AddDays(-3), Created.AddDays(-3), 1,
                    JsonNode.Parse("""{"startUtc":"2026-10-30T18:30:00+00:00","severity":7}""")),
            ],
            new Dictionary<string, string>
            {
                ["app.preferences"] = """{"culture":"de","theme":"dark"}""",
                ["app.customTags"] = $$"""[{"id":"{{TagId}}","module":"symptoms","fieldKey":"items","label":"Kribbeln in den Händen"}]""",
            },
            []);

        var backup = new BackupFile(NullLogger<BackupFile>.Instance);
        var file = await backup.WriteAsync(content, Passphrase, 100_000, CancellationToken.None);
        await File.WriteAllBytesAsync(target, file);
    }
}
