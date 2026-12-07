using Neapnote.Core.Storage;

namespace Neapnote.Ui.Tests;

internal sealed class InMemorySettingsRepository : ISettingsRepository
{
    private readonly Dictionary<string, string> _values = [];

    public int Writes { get; private set; }

    public bool Contains(string key) => _values.ContainsKey(key);

    /// <summary>While set, every read fails with this exception.</summary>
    public Exception? FailReadsWith { get; set; }

    /// <summary>While set, every write and removal fails with this exception and changes nothing.</summary>
    public Exception? FailWritesWith { get; set; }

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        FailReadsWith is { } failure
            ? Task.FromException<string?>(failure)
            : Task.FromResult(_values.GetValueOrDefault(key));

    /// <summary>While set, every write waits for it, like a write to the encrypted database on the device.</summary>
    public Task? WriteGate { get; set; }

    public async Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        if (FailWritesWith is { } failure)
        {
            throw failure;
        }

        if (WriteGate is { } gate)
        {
            await gate;
        }

        _values[key] = value;
        Writes++;
    }

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default) =>
        FailWritesWith is { } failure
            ? Task.FromException<bool>(failure)
            : Task.FromResult(_values.Remove(key));
}
