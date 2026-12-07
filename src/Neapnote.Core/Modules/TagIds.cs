using System.Text.RegularExpressions;

namespace Neapnote.Core.Modules;

/// <summary>
/// Tag references stored in payloads. Built-in tags use a stable camelCase id (<c>brainFog</c>),
/// custom tags use <c>c:</c> followed by a GUID without dashes.
/// </summary>
public static partial class TagIds
{
    public const string CustomPrefix = "c:";

    public static string NewCustomId() => CustomPrefix + Guid.NewGuid().ToString("N");

    public static bool IsCustom(string id) => CustomIdPattern().IsMatch(id);

    public static bool IsBuiltIn(string id) => BuiltInIdPattern().IsMatch(id);

    public static bool IsValid(string id) => IsBuiltIn(id) || IsCustom(id);

    [GeneratedRegex("^[a-z][A-Za-z0-9]*$")]
    private static partial Regex BuiltInIdPattern();

    [GeneratedRegex("^c:[0-9a-f]{32}$")]
    private static partial Regex CustomIdPattern();
}
