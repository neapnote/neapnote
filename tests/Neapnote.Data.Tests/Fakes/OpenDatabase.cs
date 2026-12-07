using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Neapnote.Core.Storage;
using Neapnote.Data.Repositories;

namespace Neapnote.Data.Tests.Fakes;

/// <summary>An opened database in a temp file with its repositories.</summary>
public sealed class OpenDatabase : IDisposable
{
    private OpenDatabase(TempDatabaseFile file, NeapnoteDatabase database, InMemorySecureKeyStore keys,
        ILoggerFactory loggerFactory)
    {
        Keys = keys;
        File = file;
        Database = database;
        Entries = new EntryRepository(database, loggerFactory.CreateLogger<EntryRepository>(), Changes);
        Settings = new SettingsRepository(database, loggerFactory.CreateLogger<SettingsRepository>());
        HealthSamples = new HealthSampleRepository(database, loggerFactory.CreateLogger<HealthSampleRepository>(), HealthChanges);
        HealthDays = new HealthDayRepository(database, loggerFactory.CreateLogger<HealthDayRepository>(), HealthChanges);
    }

    /// <summary>The change count that <see cref="Entries"/> moves on; pass it to a <c>BackupService</c> too.</summary>
    public EntryChanges Changes { get; } = new();

    /// <summary>The change count that <see cref="HealthSamples"/> moves on.</summary>
    public HealthValueChanges HealthChanges { get; } = new();

    public TempDatabaseFile File { get; }

    public InMemorySecureKeyStore Keys { get; }

    public NeapnoteDatabase Database { get; }

    public EntryRepository Entries { get; }

    public SettingsRepository Settings { get; }

    public HealthSampleRepository HealthSamples { get; }

    public HealthDayRepository HealthDays { get; }

    public static async Task<OpenDatabase> CreateAsync(ILoggerFactory? loggerFactory = null)
    {
        loggerFactory ??= NullLoggerFactory.Instance;
        var file = new TempDatabaseFile();
        var keys = new InMemorySecureKeyStore();
        var database = new NeapnoteDatabase(new NeapnoteDatabaseOptions(file.Path), keys, loggerFactory);
        await database.OpenAsync();
        return new OpenDatabase(file, database, keys, loggerFactory);
    }

    public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await File.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Flips the lowest bit of the first ciphertext byte of one entry.</summary>
    public async Task FlipCiphertextByteAsync(Guid entryId)
    {
        await using var connection = await File.OpenAsync();
        await using var read = connection.CreateCommand();
        read.CommandText = "SELECT ciphertext FROM entries WHERE id = $id;";
        read.Parameters.AddWithValue("$id", entryId.ToString("D"));
        var ciphertext = (byte[])(await read.ExecuteScalarAsync())!;
        ciphertext[0] ^= 0x01;

        await using var write = connection.CreateCommand();
        write.CommandText = "UPDATE entries SET ciphertext = $ciphertext WHERE id = $id;";
        write.Parameters.AddWithValue("$ciphertext", ciphertext);
        write.Parameters.AddWithValue("$id", entryId.ToString("D"));
        await write.ExecuteNonQueryAsync();
    }

    public void Dispose()
    {
        Database.Dispose();
        File.Dispose();
    }
}
