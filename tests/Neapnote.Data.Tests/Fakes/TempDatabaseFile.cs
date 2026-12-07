using Microsoft.Data.Sqlite;

namespace Neapnote.Data.Tests.Fakes;

/// <summary>A database file in a fresh temp directory, removed together with SQLite's side files on dispose.</summary>
public sealed class TempDatabaseFile : IDisposable
{
    public TempDatabaseFile()
    {
        DirectoryPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "neapnote-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
        Path = System.IO.Path.Combine(DirectoryPath, "neapnote.db");
    }

    public string DirectoryPath { get; }

    public string Path { get; }

    public async Task<SqliteConnection> OpenAsync()
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path }.ToString());
        await connection.OpenAsync();
        return connection;
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(DirectoryPath, recursive: true);
    }
}
