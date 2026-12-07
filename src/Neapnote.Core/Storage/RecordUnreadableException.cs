namespace Neapnote.Core.Storage;

/// <summary>
/// A stored record could not be decrypted or read. The message never contains record content, and the original
/// exception is deliberately not attached.
/// </summary>
public sealed class RecordUnreadableException : Exception
{
    private RecordUnreadableException(string message, Guid? entryId, string errorType)
        : base(message)
    {
        EntryId = entryId;
        ErrorType = errorType;
    }

    public Guid? EntryId { get; }

    /// <summary>Type name of the underlying error, e.g. <c>AuthenticationTagMismatchException</c>.</summary>
    public string ErrorType { get; }

    public static RecordUnreadableException ForEntry(Guid id, string errorType) =>
        new($"Entry {id:D} could not be read ({errorType}).", id, errorType);

    public static RecordUnreadableException ForSetting(string errorType) =>
        new($"A setting could not be read ({errorType}).", null, errorType);
}
