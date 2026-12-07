using Neapnote.Core.Backup;
using Neapnote.Core.Health;
using Neapnote.Core.Platform;

namespace Neapnote.Ui.Tests.Backup;

internal sealed class RecordingHaptics : IHapticsService
{
    public List<HapticKind> Kinds { get; } = [];

    /// <summary>When set, every call fails with it, like a vibration service that is gone.</summary>
    public Exception? FailWith { get; set; }

    public void Perform(HapticKind kind)
    {
        if (FailWith is { } failure)
        {
            throw failure;
        }

        Kinds.Add(kind);
    }
}

internal sealed class FakeBackupService : IBackupService
{
    public static byte[] File => [1, 2, 3, 4];

    public string? Passphrase { get; private set; }

    public bool IncludeWallpaper { get; private set; }

    public int Skipped { get; set; }

    public Exception? Failure { get; set; }

    public byte[]? LastFile { get; private set; }

    /// <summary>Returned by <see cref="ExportAsync"/> instead of the default result.</summary>
    public BackupExportResult? ExportResult { get; set; }

    /// <summary>The health values the device reports for planning a merge.</summary>
    public DeviceHealth DeviceHealth { get; set; } = DeviceHealth.None;

    public Task<BackupExportResult> ExportAsync(string passphrase, bool includeWallpaper, CancellationToken cancellationToken = default)
    {
        Passphrase = passphrase;
        IncludeWallpaper = includeWallpaper;
        if (Failure is not null)
        {
            throw Failure;
        }

        LastFile = File;
        return Task.FromResult(ExportResult ?? new BackupExportResult(LastFile, 3, Skipped));
    }

    /// <summary>What <see cref="OpenAsync"/> returns; null throws <see cref="OpenFailure"/>.</summary>
    public BackupData? Opened { get; set; }

    public BackupFailure OpenFailure { get; set; } = BackupFailure.WrongPassphraseOrDamaged;

    public Exception? ReplaceFailure { get; set; }

    public (byte[] File, string Passphrase)? OpenedWith { get; private set; }

    public BackupData? Replaced { get; private set; }

    /// <summary>Where <see cref="ReplaceAsync"/> writes, like the real one: everything is replaced.</summary>
    public InMemoryEntryRepository? Target { get; set; }

    public Task<BackupData> OpenAsync(byte[] file, string passphrase, CancellationToken cancellationToken = default)
    {
        OpenedWith = ([.. file], passphrase);
        return Opened is { } data ? Task.FromResult(data) : throw new BackupException(OpenFailure);
    }

    /// <summary>Runs at the start of <see cref="ReplaceAsync"/> and <see cref="MergeAsync"/>, before any failure.</summary>
    public Action? WhileRestoring { get; set; }

    public Task<RestoreResult> ReplaceAsync(BackupData data, CancellationToken cancellationToken = default)
    {
        WhileRestoring?.Invoke();
        if (ReplaceFailure is not null)
        {
            throw ReplaceFailure;
        }

        Replaced = data;
        if (Target is { } target)
        {
            target.Entries.Clear();
            foreach (var entry in data.Entries)
            {
                target.Entries[entry.Id] = entry;
            }

            // Like the real service: the stored entries changed.
            target.NotifyChanged();
        }

        return Task.FromResult(new RestoreResult(data.Entries.Count, data.Settings.Count, data.HasHealth ? data.HealthDayCount() : 0));
    }

    /// <summary>Unreadable device entries reported next to the readable ones in <see cref="Target"/>.</summary>
    public List<StoredEntryKey> Unreadable { get; } = [];

    public Exception? MergeFailure { get; set; }

    public MergePlan? Merged { get; private set; }

    public int DeviceReads { get; private set; }

    public Task<DeviceEntries> ReadDeviceEntriesAsync(IReadOnlyCollection<HealthSample> fileSamples,
        CancellationToken cancellationToken = default)
    {
        DeviceReads++;
        var entries = Target?.Entries.Values.ToList() ?? [];
        return Task.FromResult(new DeviceEntries(entries, [.. Unreadable], HasWallpaperImage: false) { Health = DeviceHealth });
    }

    /// <summary>Like the real one: only adds.</summary>
    public Task<MergeResult> MergeAsync(MergePlan plan, CancellationToken cancellationToken = default)
    {
        WhileRestoring?.Invoke();
        if (MergeFailure is not null)
        {
            throw MergeFailure;
        }

        Merged = plan;
        if (Target is { } target)
        {
            foreach (var entry in plan.Entries)
            {
                target.Entries.Add(entry.Id, entry);
            }

            // Like the real service: the stored entries changed.
            target.NotifyChanged();
        }

        return Task.FromResult(new MergeResult(plan.Entries.Count, plan.Settings.Count));
    }
}

internal sealed class FakeFileShare : IFileShareService
{
    public bool Available { get; set; } = true;

    public bool SaveResult { get; set; } = true;

    public bool Throw { get; set; }

    public string? SavedName { get; private set; }

    public byte[]? SavedContent { get; private set; }

    public string? SharedName { get; private set; }

    public bool IsAvailable => Available;

    public Task<bool> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        if (Throw)
        {
            throw new IOException();
        }

        SavedName = fileName;
        SavedContent = [.. content];
        return Task.FromResult(SaveResult);
    }

    public Task ShareAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        if (Throw)
        {
            throw new IOException();
        }

        SharedName = fileName;
        return Task.CompletedTask;
    }

    /// <summary>The file the next pick returns; null means the person cancels.</summary>
    public (string Name, byte[] Content)? ToPick { get; set; }

    /// <summary>When set, the pick waits for it, like a cloud provider that is still loading the file.</summary>
    public TaskCompletionSource? PickGate { get; set; }

    public async Task<PickedFile?> PickAsync(CancellationToken cancellationToken = default)
    {
        if (PickGate is { } gate)
        {
            await gate.Task;
        }

        return ToPick is { } file ? new PickedFile(file.Name, new MemoryStream(file.Content)) : null;
    }
}

internal sealed class FakeClipboard : IClipboardService
{
    public bool Supported { get; set; } = true;

    public string? Copied { get; private set; }

    public bool IsSupported => Supported;

    public Task<bool> CopySensitiveAsync(string text, CancellationToken cancellationToken = default)
    {
        Copied = text;
        return Task.FromResult(true);
    }

    /// <summary>A public text such as a project address, kept apart from the sensitive copy.</summary>
    public string? CopiedPlain { get; private set; }

    public Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default)
    {
        CopiedPlain = text;
        return Task.FromResult(Supported);
    }
}
