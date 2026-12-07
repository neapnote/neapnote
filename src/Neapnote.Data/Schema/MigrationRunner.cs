using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Neapnote.Core.Storage;

namespace Neapnote.Data.Schema;

/// <summary>
/// Brings a database to the latest schema version. Each step runs in its own transaction together with the
/// update of <c>schema_version</c>, so a failed step leaves the previous version intact.
/// </summary>
internal sealed class MigrationRunner(ILogger<MigrationRunner> logger)
{
    public Task<int> RunAsync(SqliteConnection connection, CancellationToken cancellationToken = default) =>
        RunAsync(connection, SchemaMigrations.All, cancellationToken);

    /// <returns>The schema version after the run.</returns>
    public async Task<int> RunAsync(SqliteConnection connection, IReadOnlyList<SchemaMigration> migrations,
        CancellationToken cancellationToken = default)
    {
        EnsureConsecutive(migrations);
        var target = migrations.Count == 0 ? 0 : migrations[^1].Version;

        await ExecuteAsync(connection, null,
            "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER NOT NULL);", cancellationToken);
        var current = await GetVersionAsync(connection, cancellationToken);

        if (current > target)
        {
            logger.SchemaNewerThanApp(current, target);
            throw new UnsupportedSchemaException(current, target);
        }

        if (current == target)
        {
            logger.SchemaUpToDate(current);
            return current;
        }

        logger.Migrating(current, target);
        foreach (var migration in migrations.Where(m => m.Version > current))
        {
            var start = Stopwatch.GetTimestamp();
            try
            {
                await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
                await ExecuteAsync(connection, transaction, migration.Sql, cancellationToken);
                await ExecuteAsync(connection, transaction,
                    $"DELETE FROM schema_version; INSERT INTO schema_version (version) VALUES ({migration.Version});",
                    cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.MigrationFailed(migration.Version, ex.GetType().Name);
                throw;
            }

            logger.MigrationApplied(migration.Version, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        return target;
    }

    internal static async Task<int> GetVersionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(version) FROM schema_version;";
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is long version ? (int)version : 0;
    }

    private static void EnsureConsecutive(IReadOnlyList<SchemaMigration> migrations)
    {
        for (var i = 0; i < migrations.Count; i++)
        {
            if (migrations[i].Version != i + 1)
            {
                throw new InvalidOperationException("Schema migrations must be numbered consecutively from 1.");
            }
        }
    }

    private static async Task ExecuteAsync(SqliteConnection connection, SqliteTransaction? transaction, string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
