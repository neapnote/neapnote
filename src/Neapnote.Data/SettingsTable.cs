using Microsoft.Data.Sqlite;
using Neapnote.Data.Crypto;

namespace Neapnote.Data;

/// <summary>Raw access to encrypted rows of the <c>settings</c> table.</summary>
internal static class SettingsTable
{
    public static async Task<EncryptedRecord?> ReadAsync(SqliteConnection connection, string key,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT nonce, ciphertext, tag FROM settings WHERE key = $key;";
        command.Parameters.AddWithValue("$key", key);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new EncryptedRecord((byte[])reader[0], (byte[])reader[1], (byte[])reader[2]);
    }

    public static async Task WriteAsync(SqliteConnection connection, string key, EncryptedRecord record,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO settings (key, nonce, ciphertext, tag) VALUES ($key, $nonce, $ciphertext, $tag)
            ON CONFLICT (key) DO UPDATE SET nonce = excluded.nonce, ciphertext = excluded.ciphertext, tag = excluded.tag;
            """;
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$nonce", record.Nonce);
        command.Parameters.AddWithValue("$ciphertext", record.Ciphertext);
        command.Parameters.AddWithValue("$tag", record.Tag);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<bool> DeleteAsync(SqliteConnection connection, string key,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM settings WHERE key = $key;";
        command.Parameters.AddWithValue("$key", key);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}
