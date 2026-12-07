namespace Neapnote.Data.Logging;

/// <summary>
/// Event ID ranges. IDs never change once released; new areas get their own block.
/// </summary>
internal static class LogEvents
{
    public const int Migrations = 1000;
    public const int Crypto = 2000;
    public const int Repositories = 3000;
    public const int Keys = 4000;
    public const int Backup = 5000;
    public const int Health = 6000;
}
