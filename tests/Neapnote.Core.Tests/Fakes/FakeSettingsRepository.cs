using Neapnote.Core.Storage;

namespace Neapnote.Core.Tests.Fakes;

public sealed class FakeSettingsRepository : ISettingsRepository
{
    public Dictionary<string, string> Values { get; } = [];

    public int Writes { get; private set; }

    private readonly HashSet<string> _unreadable = [];

    /// <summary>Reading <paramref name="key"/> throws like an undecryptable row, until it is written again.</summary>
    public void MakeUnreadable(string key) => _unreadable.Add(key);

    public Task<string?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        _unreadable.Contains(key)
            ? throw RecordUnreadableException.ForSetting("AuthenticationTagMismatchException")
            : Task.FromResult(Values.GetValueOrDefault(key));

    public Task SetAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        Values[key] = value;
        _unreadable.Remove(key);
        Writes++;
        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        _unreadable.Remove(key);
        return Task.FromResult(Values.Remove(key));
    }
}
