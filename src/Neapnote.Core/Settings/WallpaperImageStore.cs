using Neapnote.Core.Storage;

namespace Neapnote.Core.Settings;

/// <summary>
/// The own picture as its own encrypted setting, apart from <c>app.preferences</c>, so that the preferences stay
/// small. Kept in memory once read; nothing is written to disk unencrypted. Whether it is shown decides
/// <see cref="AppPreferences.Wallpaper"/>.
/// </summary>
public sealed class WallpaperImageStore(ISettingsRepository repository)
{
    internal const string Key = "app.wallpaperImage";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private byte[]? _image;
    private bool _loaded;

    /// <summary>Raised after the picture was stored or removed.</summary>
    public event Action? Changed;

    /// <summary>
    /// The stored picture, or <c>null</c> when there is none. A value that is not a valid picture counts as none and
    /// stays in place until a new one replaces it.
    /// </summary>
    /// <exception cref="RecordUnreadableException">The stored value cannot be decrypted.</exception>
    public async Task<byte[]?> GetAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!_loaded)
            {
                _image = Decode(await repository.GetAsync(Key, cancellationToken));
                _loaded = true;
            }

            return _image;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Forgets the cached picture so that the next read loads it again (after a restore).</summary>
    public async Task ReloadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _image = null;
            _loaded = false;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
    }

    /// <exception cref="ArgumentException">The bytes are not a JPEG or too large (<see cref="WallpaperImage.IsStorable"/>).</exception>
    public async Task SetAsync(byte[] jpeg, CancellationToken cancellationToken = default)
    {
        if (!WallpaperImage.IsStorable(jpeg))
        {
            throw new ArgumentException("Only a JPEG within the size limit can be stored.", nameof(jpeg));
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await repository.SetAsync(Key, Convert.ToBase64String(jpeg), cancellationToken);
            _image = jpeg;
            _loaded = true;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
    }

    public async Task RemoveAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await repository.RemoveAsync(Key, cancellationToken);
            _image = null;
            _loaded = true;
        }
        finally
        {
            _gate.Release();
        }

        Changed?.Invoke();
    }

    private static byte[]? Decode(string? stored)
    {
        if (stored is null)
        {
            return null;
        }

        var buffer = new byte[stored.Length * 3 / 4];
        return Convert.TryFromBase64String(stored, buffer, out var written) && WallpaperImage.IsStorable(buffer.AsSpan(0, written))
            ? buffer[..written]
            : null;
    }
}
