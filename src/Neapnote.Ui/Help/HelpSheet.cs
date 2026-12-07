namespace Neapnote.Ui.Help;

/// <summary>
/// Opens the help sheet of <c>HelpHost</c> from a tap (the info button), the same content as a long press on an
/// element with <c>data-help</c>. Scoped: one per circuit, like the host.
/// </summary>
public sealed class HelpSheet
{
    internal event Func<string, Task>? Requested;

    public Task ShowAsync(string target) => Requested?.Invoke(target) ?? Task.CompletedTask;
}
