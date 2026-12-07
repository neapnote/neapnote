using Neapnote.Core.Modules;

namespace Neapnote.Core.Entries;

/// <summary>
/// A stored payload could not be read. The message names only module and version, never payload content.
/// </summary>
public sealed class PayloadFormatException : Exception
{
    private PayloadFormatException(string message, ModuleId module, int version)
        : base(message)
    {
        Module = module;
        Version = version;
    }

    public ModuleId Module { get; }

    public int Version { get; }

    internal static PayloadFormatException UnsupportedVersion(ModuleId module, int version) =>
        new($"Payload version {version} of module '{module.ToKey()}' is not supported.", module, version);

    internal static PayloadFormatException Unreadable(ModuleId module, int version) =>
        new($"Payload of module '{module.ToKey()}' (version {version}) could not be read.", module, version);
}
