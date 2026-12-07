using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Neapnote.Core.CheckIn;
using Neapnote.Core.Entries;
using Neapnote.Core.Modules;
using Neapnote.Ui.Localization;

namespace Neapnote.Ui.Components;

/// <summary>
/// Shared behavior of the check-in cards: holds the payload of one module on one day, saves changes after a short
/// delay and offers "as yesterday". Cards are keyed by day, so <see cref="Day"/> does not change during their life.
/// </summary>
public abstract class CheckInCardBase<TPayload> : NeapnoteComponentBase
    where TPayload : ModulePayload, new()
{
    private bool _hasSource;
    private bool _copied;
    private IDisposable? _tracking;

    [Parameter, EditorRequired]
    public DateOnly Day { get; set; }

    [Parameter, EditorRequired]
    public DetailLevel Level { get; set; }

    /// <summary>The stored payload of the day, if any.</summary>
    [Parameter]
    public ModulePayload? Initial { get; set; }

    /// <summary>Told about every change of the payload, also a copy from yesterday.</summary>
    [Parameter]
    public Action<ModulePayload>? OnPayloadChanged { get; set; }

    [Inject]
    private ModuleEntryService Entries { get; set; } = default!;

    [Inject]
    private YesterdayCopier Yesterday { get; set; } = default!;

    [Inject]
    private PendingSaves Pending { get; set; } = default!;

    [Inject]
    private ILogger<CheckInCardBase<TPayload>> Logger { get; set; } = default!;

    protected abstract ModuleId Module { get; }

    /// <summary>The pause after the last change before saving; cards with typed text wait longer than the default.</summary>
    protected virtual TimeSpan? AutosaveDelay => null;

    protected TPayload Payload { get; private set; } = new();

    protected bool CanCopy { get; private set; }

    protected AutosaveState SaveState => Session is { State: AutosaveState.Idle } && _copied ? AutosaveState.Saved : Session?.State ?? AutosaveState.Idle;

    private AutosaveSession? Session { get; set; }

    protected override async Task OnInitializedAsync()
    {
        var day = Day;
        Payload = Initial as TPayload ?? new TPayload();
        Session = new AutosaveSession((payload, token) => Entries.SaveAsync(day, payload, token), AutosaveDelay);
        Session.StateChanged += OnSessionChanged;
        _tracking = Pending.Track(Session);
        _hasSource = await Yesterday.HasSourceAsync(day, Module);
        CanCopy = _hasSource && Payload.IsEmpty();
    }

    /// <summary>Applies a change made by the person and queues it for saving.</summary>
    protected void Update(TPayload payload)
    {
        Payload = payload;
        CanCopy = _hasSource && payload.IsEmpty();
        _copied = false;
        Session!.Queue(payload);
        OnPayloadChanged?.Invoke(payload);
    }

    protected async Task CopyFromYesterdayAsync()
    {
        // A change that waits for its save (e.g. the card was just emptied) must not land after the copy.
        await Session!.FlushAsync();
        var result = await Yesterday.CopyAsync(Day, Module);
        if (result is { Status: CopyStatus.Copied, Payload: TPayload payload })
        {
            Payload = payload;
            CanCopy = false;
            _copied = true;
            OnPayloadChanged?.Invoke(payload);
        }
    }

    protected Task RetryAsync() => Session!.RetryAsync();

    /// <summary>Saves a change that still waits for its pause, e.g. when a text field loses focus.</summary>
    protected Task FlushAsync() => Session!.FlushAsync();

    protected override async ValueTask DisposeAsyncCore()
    {
        _tracking?.Dispose();
        if (Session is { } session)
        {
            session.StateChanged -= OnSessionChanged;
            await session.DisposeAsync();
        }
    }

    private void OnSessionChanged()
    {
        if (Session!.State == AutosaveState.Failed)
        {
            CheckInLog.SaveFailed(Logger, Session.LastErrorType ?? "Unknown");
        }

        _ = InvokeAsync(StateHasChanged);
    }
}

internal static partial class CheckInLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Autosave failed with {ErrorType}.")]
    public static partial void SaveFailed(ILogger logger, string errorType);
}
