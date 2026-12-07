using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Core.Storage;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests;

/// <summary>
/// Health data must not be readable from the database files or from logs.
/// </summary>
public class NoPlaintextTests
{
    private readonly FakeClock _clock = new(new DateTimeOffset(2000, 1, 1, 8, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Database_files_contain_no_plaintext_health_data()
    {
        Guid someId;
        string directory;
        byte[][] files;
        using (var db = await OpenDatabase.CreateAsync())
        {
            await WriteSentinelsAsync(db);
            someId = (await db.Entries.GetRangeAsync(Sentinels.Day, Sentinels.Day)).Entries[0].Id;
            directory = db.File.DirectoryPath;
            SqliteConnection.ClearAllPools();
            files = [.. Directory.GetFiles(directory).Select(File.ReadAllBytes)];
        }

        Assert.NotEmpty(files);
        // Positive control: unencrypted metadata is found, so the search itself works.
        Assert.Contains(files, f => Contains(f, someId.ToString("D")));
        foreach (var needle in Sentinels.All.Concat(["\"text\"", "\"doseNote\"", "\"suspectedTrigger\""]))
        {
            Assert.DoesNotContain(files, f => Contains(f, needle));
        }
    }

    [Fact]
    public async Task Crypto_and_repository_operations_log_no_plaintext()
    {
        var loggerFactory = new CapturingLoggerFactory();
        using (var db = await OpenDatabase.CreateAsync(loggerFactory))
        {
            var entries = await WriteSentinelsAsync(db);
            await db.Entries.GetAsync(entries[0].Id);
            await db.Entries.GetRangeAsync(Sentinels.Day, Sentinels.Day);
            await db.Entries.GetModuleAsync(ModuleId.Crash);
            await db.Entries.GetModuleAsync(ModuleId.Crash, Sentinels.Day, Sentinels.Day);
            await db.Settings.GetAsync("note.draft");

            // The crash flow: start (the sentinel crash is still running and is returned), end and a change (Core does not log; the repository does).
            var crashes = new CrashService(db.Entries, _clock, db.Changes);
            var started = await crashes.StartAsync();
            await crashes.StartAsync();
            await crashes.EndAsync(started.Entry!.Id);
            await crashes.SaveAsync(null, new CrashPayload
            {
                StartUtc = _clock.UtcNow.AddMinutes(-1), SuspectedTrigger = Sentinels.Trigger,
            });
            await crashes.CrashesOverlappingAsync(Sentinels.Day);
            await db.Entries.GetRangeWithModuleAsync(Sentinels.Day, Sentinels.Day, ModuleId.Crash);
            await db.Entries.GetRangeOfModulesAsync(Sentinels.Day, Sentinels.Day,
                Enum.GetValues<ModuleId>(), ModuleId.Crash);

            // Error paths: changed byte, swapped associated data, swapped settings.
            await db.FlipCiphertextByteAsync(entries[0].Id);
            await db.ExecuteAsync("UPDATE entries SET module = 'energy' WHERE id = $id;",
                ("$id", entries[1].Id.ToString("D")));
            await db.ExecuteAsync("""
                UPDATE settings SET (nonce, ciphertext, tag) =
                    (SELECT nonce, ciphertext, tag FROM settings WHERE key = 'other')
                WHERE key = 'note.draft';
                """);
            await Assert.ThrowsAsync<RecordUnreadableException>(() => db.Entries.GetAsync(entries[0].Id));
            Assert.Equal(2, (await db.Entries.GetRangeAsync(Sentinels.Day, Sentinels.Day)).SkippedCount);
            Assert.Equal(2, (await db.Entries.GetRangeOfModulesAsync(Sentinels.Day, Sentinels.Day,
                Enum.GetValues<ModuleId>(), ModuleId.Crash)).SkippedCount);

            // An unreadable crash is skipped by the crash flow, too.
            await db.FlipCiphertextByteAsync(entries[2].Id);
            db.Changes.Notify(); // the byte was changed behind the repository's back
            Assert.Equal(1, (await crashes.GetAllAsync()).SkippedCount);
            await crashes.StartAsync();
            await Assert.ThrowsAsync<RecordUnreadableException>(() => db.Settings.GetAsync("note.draft"));
            await Assert.ThrowsAsync<ArgumentException>(() => db.Entries.SaveAsync(
                Entry.Create(Sentinels.Day, new NotePayload { Text = new string('x', 100_000) + Sentinels.NoteText }, _clock)));

            await db.Entries.DeleteAsync(entries[2].Id);
            await db.Settings.RemoveAsync("other");

            // Key mismatch with the same file.
            var otherKeys = new InMemorySecureKeyStore();
            await otherKeys.SetAsync(NeapnoteDatabase.DataKeyName, RandomNumberGenerator.GetBytes(32));
            using var mismatched = new NeapnoteDatabase(
                new NeapnoteDatabaseOptions(db.File.Path), otherKeys, loggerFactory);
            await Assert.ThrowsAsync<KeyMismatchException>(() => mismatched.OpenAsync());
        }

        var logs = loggerFactory.Logs;
        // The paths above were actually logged.
        Assert.Contains(logs, l => l.EventId.Id == 1001);
        Assert.Contains(logs, l => l.EventId.Id == 2001);
        Assert.Contains(logs, l => l.EventId.Id == 2004);
        Assert.Contains(logs, l => l.EventId.Id == 3001);
        Assert.Contains(logs, l => l.EventId.Id == 3002);
        Assert.Contains(logs, l => l.EventId.Id == 3004);
        Assert.Contains(logs, l => l.EventId.Id == 3011);

        var forbidden = Sentinels.All
            .Append(Sentinels.Day.ToString("yyyy-MM-dd"))
            .Append("note.draft")
            .Append("medication")
            .Append("crash")
            .ToList();
        foreach (var log in logs)
        {
            Assert.Null(log.Exception);
            var texts = log.StateValues.Append(log.Message).OfType<string>();
            foreach (var text in texts)
            {
                foreach (var needle in forbidden)
                {
                    Assert.DoesNotContain(needle, text, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
    }

    private async Task<IReadOnlyList<Entry>> WriteSentinelsAsync(OpenDatabase db)
    {
        var entries = Sentinels.Entries(_clock);
        foreach (var entry in entries)
        {
            await db.Entries.SaveAsync(entry);
        }

        await db.Settings.SetAsync("note.draft", Sentinels.SettingValue);
        await db.Settings.SetAsync("other", "x");
        return entries;
    }

    private static bool Contains(byte[] haystack, string needle) =>
        haystack.AsSpan().IndexOf(Encoding.UTF8.GetBytes(needle)) >= 0;
}
