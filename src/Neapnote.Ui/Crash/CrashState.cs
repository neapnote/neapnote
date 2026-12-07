using Microsoft.Extensions.Logging;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;

namespace Neapnote.Ui.Crash;

/// <summary>What the crash editor opens for: an existing crash, or a new one on a past day.</summary>
public sealed record CrashEditorRequest(Guid? Id, DateOnly Day);

/// <summary>
/// The running crash and the crash editor of one session, shared by the banner, the Today card, the editor and the
/// settings. Every change goes through here, so all of them show the same state.
/// </summary>
public sealed class CrashState(CrashService crashes, ILogger<CrashState> logger)
{
    private int _runningVersion;

    public Entry? Running { get; private set; }

    /// <summary>The crash that was just ended; the banner then offers to set its severity until the person navigates.</summary>
    public Entry? JustEnded { get; private set; }

    public CrashEditorRequest? Editor { get; private set; }

    public event Action? Changed;

    public async Task RefreshAsync()
    {
        // A later refresh, start or end knows better than this read.
        var version = ++_runningVersion;
        try
        {
            var running = await crashes.GetRunningAsync();
            if (version == _runningVersion)
            {
                Running = running;
            }
        }
        catch (Exception ex)
        {
            CrashLog.Failed(logger, ex.GetType().Name);
            if (version == _runningVersion)
            {
                Running = null;
            }
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Forgets the editor, the severity prompt and the running crash, then reads the running crash again. Used after a
    /// restore replaced all data, so that nothing of the old state stays on screen.
    /// </summary>
    public Task ResetAsync()
    {
        Editor = null;
        JustEnded = null;
        Running = null;
        return RefreshAsync();
    }

    /// <summary>One crash for the editor: <see cref="CrashResult.NotFound"/> if it is gone, <see cref="CrashResult.StorageFailed"/> if reading failed.</summary>
    public Task<CrashSaveResult> LoadAsync(Guid id) => RunAsync(async () =>
    {
        var crash = (await crashes.GetAllAsync()).Crashes.FirstOrDefault(c => c.Id == id);
        return crash is null ? new CrashSaveResult(CrashResult.NotFound) : new CrashSaveResult(CrashResult.Saved, crash);
    });

    /// <summary>The crashes that touch the day; null if reading failed.</summary>
    public async Task<IReadOnlyList<Entry>?> GetDayAsync(DateOnly day)
    {
        try
        {
            return await crashes.CrashesOverlappingAsync(day);
        }
        catch (Exception ex)
        {
            CrashLog.Failed(logger, ex.GetType().Name);
            return null;
        }
    }

    public async Task<CrashSaveResult> StartAsync()
    {
        var result = await RunAsync(() => crashes.StartAsync());
        if (result.Result == CrashResult.Saved)
        {
            JustEnded = null;
            _runningVersion++;
            Running = result.Entry;
            Changed?.Invoke();
        }

        return result;
    }

    /// <summary>
    /// Ends the crash now. With <paramref name="askSeverity"/> the banner then offers the severity and a correction of
    /// the end; the settings end a crash without it, because the question would reach the person much later, out of context.
    /// </summary>
    public async Task<CrashSaveResult> EndAsync(Guid id, bool askSeverity = true)
    {
        var result = await RunAsync(() => crashes.EndAsync(id));
        if (result.Result == CrashResult.Saved)
        {
            _runningVersion++;
            Running = null;
            JustEnded = askSeverity ? result.Entry : null;
            Changed?.Invoke();
        }

        return result;
    }

    public async Task<CrashSaveResult> SaveAsync(Guid? id, CrashPayload payload)
    {
        var result = await RunAsync(() => crashes.SaveAsync(id, payload));
        if (result.Result == CrashResult.Saved)
        {
            await AfterChangeAsync(result.Entry!);
        }

        return result;
    }

    public Task<CrashSaveResult> ValidateAsync(Guid? id, CrashPayload payload) =>
        RunAsync(() => crashes.ValidateAsync(id, payload));

    /// <summary>True when the crash is gone, also if it already was; false if deleting failed.</summary>
    public async Task<bool> DeleteAsync(Guid id)
    {
        try
        {
            await crashes.DeleteAsync(id);
            await AfterChangeAsync(null, id);
            return true;
        }
        catch (Exception ex)
        {
            CrashLog.Failed(logger, ex.GetType().Name);
            return false;
        }
    }

    /// <summary>Sets the severity of the crash that was just ended; null takes it back.</summary>
    public async Task<CrashSaveResult> SetSeverityAsync(int? severity)
    {
        if (JustEnded is not { } ended)
        {
            return new CrashSaveResult(CrashResult.NotFound);
        }

        var payload = CrashService.PayloadOf(ended) with { Severity = severity };
        var result = await RunAsync(() => crashes.SaveAsync(ended.Id, payload));
        if (result.Result == CrashResult.Saved)
        {
            JustEnded = result.Entry;
            Changed?.Invoke();
        }

        return result;
    }

    public void DismissPrompt()
    {
        if (JustEnded is not null)
        {
            JustEnded = null;
            Changed?.Invoke();
        }
    }

    public void OpenEditor(Guid id, DateOnly day) => Open(new CrashEditorRequest(id, day));

    public void OpenNew(DateOnly day) => Open(new CrashEditorRequest(null, day));

    public void CloseEditor()
    {
        if (Editor is not null)
        {
            Editor = null;
            Changed?.Invoke();
        }
    }

    private void Open(CrashEditorRequest request)
    {
        Editor = request;
        Changed?.Invoke();
    }

    private async Task AfterChangeAsync(Entry? saved, Guid? deleted = null)
    {
        if (JustEnded is { } ended && (saved?.Id == ended.Id || deleted == ended.Id))
        {
            JustEnded = saved;
        }

        await RefreshAsync();
    }

    private async Task<CrashSaveResult> RunAsync(Func<Task<CrashSaveResult>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex)
        {
            // Only the type: the message may carry data.
            CrashLog.Failed(logger, ex.GetType().Name);
            return new CrashSaveResult(CrashResult.StorageFailed);
        }
    }
}

internal static partial class CrashLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "A crash change failed with {ErrorType}.")]
    public static partial void Failed(ILogger logger, string errorType);
}
