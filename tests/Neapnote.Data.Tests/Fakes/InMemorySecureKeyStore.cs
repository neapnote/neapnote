using Neapnote.Core.Platform;

namespace Neapnote.Data.Tests.Fakes;

public sealed class InMemorySecureKeyStore : ISecureKeyStore
{
    private readonly Dictionary<string, byte[]> _values = [];

    public Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default) =>
        Task.FromResult(_values.TryGetValue(name, out var value) ? value.ToArray() : null);

    public Task SetAsync(string name, byte[] value, CancellationToken cancellationToken = default)
    {
        _values[name] = value.ToArray();
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string name, CancellationToken cancellationToken = default)
    {
        _values.Remove(name);
        return Task.CompletedTask;
    }
}
