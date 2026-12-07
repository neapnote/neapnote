using Microsoft.Extensions.Logging;
using Neapnote.Data.Logging;

namespace Neapnote.Data.Schema;

internal static partial class MigrationLog
{
    [LoggerMessage(EventId = LogEvents.Migrations + 1, Level = LogLevel.Information,
        Message = "Migrating schema from version {FromVersion} to {ToVersion}")]
    public static partial void Migrating(this ILogger logger, int fromVersion, int toVersion);

    [LoggerMessage(EventId = LogEvents.Migrations + 2, Level = LogLevel.Debug,
        Message = "Applied schema version {Version} in {ElapsedMs} ms")]
    public static partial void MigrationApplied(this ILogger logger, int version, long elapsedMs);

    [LoggerMessage(EventId = LogEvents.Migrations + 3, Level = LogLevel.Debug,
        Message = "Schema is up to date at version {Version}")]
    public static partial void SchemaUpToDate(this ILogger logger, int version);

    [LoggerMessage(EventId = LogEvents.Migrations + 4, Level = LogLevel.Error,
        Message = "Schema version {DatabaseVersion} is newer than supported version {SupportedVersion}")]
    public static partial void SchemaNewerThanApp(this ILogger logger, int databaseVersion, int supportedVersion);

    [LoggerMessage(EventId = LogEvents.Migrations + 5, Level = LogLevel.Error,
        Message = "Schema migration to version {Version} failed with {ErrorType}")]
    public static partial void MigrationFailed(this ILogger logger, int version, string errorType);
}
