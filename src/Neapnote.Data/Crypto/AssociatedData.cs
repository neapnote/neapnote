using System.Globalization;
using System.Text;
using Neapnote.Core.Health;
using Neapnote.Core.Modules;

namespace Neapnote.Data.Crypto;

/// <summary>
/// Associated data per table. The versioned prefix keeps records from being swapped within a
/// table or between tables. The format is persisted implicitly and must never change for <c>v1</c>.
/// </summary>
internal static class AssociatedData
{
    private const string Prefix = "neapnote/v1/";

    public static byte[] ForEntry(Guid id, DateOnly day, ModuleId module, int payloadVersion) =>
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"{Prefix}entry|{id:D}|{day:yyyy-MM-dd}|{module.ToKey()}|{payloadVersion}"));

    /// <summary>The ID is the record ID from Health Connect, written as given.</summary>
    public static byte[] ForHealthSample(string id, DateOnly day, HealthDataKind kind, string origin,
        DateTimeOffset startUtc) =>
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture,
            $"{Prefix}health|{id}|{day:yyyy-MM-dd}|{kind.ToKey()}|{origin}|{startUtc.ToUniversalTime():O}"));

    public static byte[] ForHealthDay(DateOnly day) =>
        Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{Prefix}healthday|{day:yyyy-MM-dd}"));

    public static byte[] ForSetting(string key) =>
        Encoding.UTF8.GetBytes($"{Prefix}settings|{key}");
}
