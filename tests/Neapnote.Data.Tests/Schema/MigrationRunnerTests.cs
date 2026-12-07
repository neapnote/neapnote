using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Storage;
using Neapnote.Data.Schema;
using Neapnote.Data.Tests.Fakes;

namespace Neapnote.Data.Tests.Schema;

public class MigrationRunnerTests
{
    private readonly MigrationRunner _runner = new(NullLogger<MigrationRunner>.Instance);

    [Fact]
    public async Task Migrates_an_empty_database_from_0_to_current()
    {
        using var file = new TempDatabaseFile();
        await using var connection = await file.OpenAsync();

        var version = await _runner.RunAsync(connection);

        Assert.Equal(SchemaMigrations.CurrentVersion, version);
        Assert.Equal(SchemaMigrations.CurrentVersion, await MigrationRunner.GetVersionAsync(connection, default));
        Assert.Equal(
            ["entries", "health_days", "health_samples", "schema_version", "settings", "settings_unreadable"],
            (await QueryNamesAsync(connection, "table")).Where(n => n != "sqlite_sequence"));
        Assert.Equal(
            ["ix_entries_day", "ix_entries_module_day", "ix_health_samples_day", "ix_health_samples_slot"],
            (await QueryNamesAsync(connection, "index")).Where(n => n.StartsWith("ix_", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Running_twice_keeps_the_version()
    {
        using var file = new TempDatabaseFile();
        await using var connection = await file.OpenAsync();

        await _runner.RunAsync(connection);
        var version = await _runner.RunAsync(connection);

        Assert.Equal(SchemaMigrations.CurrentVersion, version);
    }

    [Fact]
    public async Task Continues_from_an_intermediate_version()
    {
        using var file = new TempDatabaseFile();
        await using var connection = await file.OpenAsync();
        SchemaMigration[] first = [new(1, "CREATE TABLE a (x INTEGER);")];
        SchemaMigration[] both = [.. first, new(2, "CREATE TABLE b (x INTEGER);")];

        await _runner.RunAsync(connection, first);
        var version = await _runner.RunAsync(connection, both);

        Assert.Equal(2, version);
        Assert.Contains("b", await QueryNamesAsync(connection, "table"));
    }

    [Fact]
    public async Task A_failing_step_is_rolled_back_and_keeps_the_previous_version()
    {
        using var file = new TempDatabaseFile();
        await using var connection = await file.OpenAsync();
        SchemaMigration[] migrations =
        [
            new(1, "CREATE TABLE a (x INTEGER);"),
            new(2, "CREATE TABLE b (x INTEGER); THIS IS NOT SQL;"),
        ];

        await Assert.ThrowsAsync<SqliteException>(() => _runner.RunAsync(connection, migrations));

        Assert.Equal(1, await MigrationRunner.GetVersionAsync(connection, default));
        Assert.DoesNotContain("b", await QueryNamesAsync(connection, "table"));
    }

    [Fact]
    public async Task A_newer_database_is_rejected()
    {
        using var file = new TempDatabaseFile();
        await using var connection = await file.OpenAsync();
        await _runner.RunAsync(connection, [new(1, "SELECT 1;"), new(2, "SELECT 1;")]);

        var ex = await Assert.ThrowsAsync<UnsupportedSchemaException>(
            () => _runner.RunAsync(connection, [new(1, "SELECT 1;")]));

        Assert.Equal(2, ex.DatabaseVersion);
        Assert.Equal(1, ex.SupportedVersion);
    }

    [Fact]
    public async Task Gaps_in_the_version_sequence_are_rejected()
    {
        using var file = new TempDatabaseFile();
        await using var connection = await file.OpenAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _runner.RunAsync(connection, [new(1, "SELECT 1;"), new(3, "SELECT 1;")]));
    }

    [Fact]
    public async Task Version_4_keeps_stored_raw_values_and_allows_the_same_start_twice()
    {
        using var file = new TempDatabaseFile();
        await using var connection = await file.OpenAsync();
        await _runner.RunAsync(connection, SchemaMigrations.All.Take(3).ToList());
        await ExecuteAsync(connection, """
            INSERT INTO health_samples (id, day, kind, origin, start_utc, end_utc, nonce, ciphertext, tag)
            VALUES ('a', '2026-11-05', 'steps', 'app', '2026-11-05T08:00:00.0000000+00:00',
                    '2026-11-05T08:15:00.0000000+00:00', X'01', X'0203', X'04');
            """);

        await _runner.RunAsync(connection);
        await ExecuteAsync(connection, """
            INSERT INTO health_samples (id, day, kind, origin, start_utc, end_utc, nonce, ciphertext, tag)
            VALUES ('b', '2026-11-05', 'steps', 'app', '2026-11-05T08:00:00.0000000+00:00',
                    '2026-11-05T08:15:00.0000000+00:00', X'05', X'0607', X'08');
            """);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, day, kind, origin, start_utc, end_utc, from_backup, hex(nonce), hex(ciphertext), hex(tag)
            FROM health_samples ORDER BY id;
            """;
        var rows = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i))));
            }
        }

        Assert.Equal(
        [
            "a|2026-11-05|steps|app|2026-11-05T08:00:00.0000000+00:00|2026-11-05T08:15:00.0000000+00:00|0|01|0203|04",
            "b|2026-11-05|steps|app|2026-11-05T08:00:00.0000000+00:00|2026-11-05T08:15:00.0000000+00:00|0|05|0607|08",
        ], rows);
    }

    [Fact]
    public void Released_migrations_are_numbered_consecutively()
    {
        Assert.Equal(
            Enumerable.Range(1, SchemaMigrations.All.Count),
            SchemaMigrations.All.Select(m => m.Version));
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<string>> QueryNamesAsync(SqliteConnection connection, string type)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = $type ORDER BY name;";
        command.Parameters.AddWithValue("$type", type);
        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
