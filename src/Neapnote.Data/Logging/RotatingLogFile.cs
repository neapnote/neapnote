using System.Text;

namespace Neapnote.Data.Logging;

/// <summary>
/// A log file that rotates by size: <c>app.log</c>, then <c>app.log.1</c> and so on, at most
/// <c>maxFiles</c> files of at most <c>maxBytes</c> each. Writing never throws; a failing disk loses log lines,
/// not the app.
/// </summary>
public sealed class RotatingLogFile
{
    public const long DefaultMaxBytes = 256 * 1024;
    public const int DefaultMaxFiles = 3;

    private readonly string _directory;
    private readonly string _baseName;
    private readonly long _maxBytes;
    private readonly int _maxFiles;
    private readonly object _gate = new();

    public RotatingLogFile(string directory, string baseName = "app.log", long maxBytes = DefaultMaxBytes,
        int maxFiles = DefaultMaxFiles)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxFiles, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 16);
        _directory = directory;
        _baseName = baseName;
        _maxBytes = maxBytes;
        _maxFiles = maxFiles;
    }

    public string CurrentPath => Path.Combine(_directory, _baseName);

    public void Append(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        if (bytes.Length > _maxBytes)
        {
            // A single oversized line is cut so that the size limit holds.
            bytes = [.. bytes.AsSpan(0, (int)_maxBytes - 1), (byte)'\n'];
        }

        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                var size = File.Exists(CurrentPath) ? new FileInfo(CurrentPath).Length : 0;
                if (size > 0 && size + bytes.Length > _maxBytes)
                {
                    Rotate();
                }

                using var stream = new FileStream(CurrentPath, FileMode.Append, FileAccess.Write, FileShare.Read);
                stream.Write(bytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never take the app down.
            }
        }
    }

    private void Rotate()
    {
        if (_maxFiles == 1)
        {
            File.Delete(CurrentPath);
            return;
        }

        var oldest = $"{CurrentPath}.{_maxFiles - 1}";
        if (File.Exists(oldest))
        {
            File.Delete(oldest);
        }

        for (var i = _maxFiles - 2; i >= 1; i--)
        {
            var from = $"{CurrentPath}.{i}";
            if (File.Exists(from))
            {
                File.Move(from, $"{CurrentPath}.{i + 1}");
            }
        }

        File.Move(CurrentPath, $"{CurrentPath}.1");
    }
}
