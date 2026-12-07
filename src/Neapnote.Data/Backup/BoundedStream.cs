using Neapnote.Core.Backup;

namespace Neapnote.Data.Backup;

/// <summary>
/// Passes reads or writes through to <paramref name="inner"/> and counts the bytes; more than
/// <paramref name="maxBytes"/> fails with <see cref="BackupFailure.TooLarge"/>. Bounds the plain JSON of a backup in
/// both directions without holding it in memory.
/// </summary>
internal sealed class BoundedStream(Stream inner, long maxBytes) : Stream
{
    public long Count { get; private set; }

    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => false;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => Count;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var read = inner.Read(buffer);
        Add(read);
        return read;
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Add(buffer.Length);
        inner.Write(buffer);
    }

    public override void Flush() => inner.Flush();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    private void Add(int bytes)
    {
        Count += bytes;
        if (Count > maxBytes)
        {
            throw new BackupException(BackupFailure.TooLarge);
        }
    }
}
