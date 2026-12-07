using Neapnote.Core.Platform;
using Neapnote.Data;
using Neapnote.Data.Keys;

namespace Neapnote.DevHost.Platform;

/// <summary>
/// Development-only key store: values lie unprotected in files next to the dev database, so the database
/// survives restarts. Never use this outside the DevHost.
/// </summary>
public sealed class FileSecureKeyStore(string directory) : IRenewableKeyStore
{
    public IReadOnlyList<string> KeyFiles => [PathFor(NeapnoteDatabase.DataKeyName)];

    // Plain files: a new key needs no new platform key.
    public Task PrepareNewKeyAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public async Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default)
    {
        var path = PathFor(name);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    public Task SetAsync(string name, byte[] value, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(directory);
        return File.WriteAllBytesAsync(PathFor(name), value, cancellationToken);
    }

    public Task RemoveAsync(string name, CancellationToken cancellationToken = default)
    {
        File.Delete(PathFor(name));
        return Task.CompletedTask;
    }

    private string PathFor(string name) => Path.Combine(directory, name + ".key");
}
