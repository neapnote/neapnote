namespace Neapnote.Core.Storage;

/// <summary>The database was written by a newer app version and cannot be opened.</summary>
public sealed class UnsupportedSchemaException(int databaseVersion, int supportedVersion)
    : Exception($"Database schema version {databaseVersion} is newer than the supported version {supportedVersion}.")
{
    public int DatabaseVersion { get; } = databaseVersion;

    public int SupportedVersion { get; } = supportedVersion;
}
