namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>Forward reader over a seekable save with one small buffer, so a save of any size is
/// decoded without holding the file in memory. Offsets are absolute file offsets. The caller
/// checks <see cref="Remaining"/> first: a count that comes from the save never sizes a buffer
/// the file cannot fill.</summary>
internal sealed class LegacyByteSource
{
    private const int BufferSize = 64 * 1024;
    private readonly Stream stream;
    private byte[] buffer = new byte[BufferSize];
    private int next, end;

    public LegacyByteSource(Stream stream)
    {
        if (!stream.CanSeek) throw new ArgumentException("A legacy save is read from a seekable stream.", nameof(stream));
        this.stream = stream;
        Length = stream.Length;
        stream.Position = 0;
    }

    public long Length { get; }
    public long Position { get; private set; }
    public long Remaining => Length - Position;

    public void Seek(long position)
    {
        stream.Position = position;
        Position = position;
        next = end = 0;
    }

    /// <summary>The next <paramref name="count"/> bytes, valid until the next call; does not move.</summary>
    public ReadOnlySpan<byte> Peek(int count)
    {
        if (count > end - next) Fill(count);
        return buffer.AsSpan(next, count);
    }

    /// <summary>The next <paramref name="count"/> bytes, valid until the next call.</summary>
    public ReadOnlySpan<byte> Take(int count)
    {
        var span = Peek(count);
        next += count;
        Position += count;
        return span;
    }

    /// <summary>Copies the next bytes to <paramref name="target"/>, past the buffer for large payloads.</summary>
    public void CopyTo(Span<byte> target)
    {
        var buffered = Math.Min(target.Length, end - next);
        buffer.AsSpan(next, buffered).CopyTo(target);
        next += buffered;
        stream.ReadExactly(target[buffered..]);
        Position += target.Length;
    }

    private void Fill(int count)
    {
        var kept = end - next;
        var target = count > buffer.Length ? new byte[count] : buffer;
        buffer.AsSpan(next, kept).CopyTo(target);
        buffer = target;
        next = 0;
        end = kept + stream.ReadAtLeast(buffer.AsSpan(kept), count - kept);
    }

    /// <summary>The offset of <paramref name="needle"/> at or after <see cref="Position"/>, or -1. Does not move.</summary>
    public long Find(ReadOnlySpan<byte> needle)
    {
        var start = Position;
        var chunk = new byte[BufferSize];
        stream.Position = start;
        long at = start, found = -1;
        for (var kept = 0; ;)
        {
            var read = stream.ReadAtLeast(chunk.AsSpan(kept), 1, throwOnEndOfStream: false);
            if (read == 0) break;
            var filled = kept + read;
            var index = chunk.AsSpan(0, filled).IndexOf(needle);
            if (index >= 0) { found = at + index; break; }
            // A match may straddle two chunks.
            kept = Math.Min(filled, needle.Length - 1);
            chunk.AsSpan(filled - kept, kept).CopyTo(chunk);
            at += filled - kept;
        }
        Seek(start);
        return found;
    }

    /// <summary>A forward stream over bytes [<paramref name="start"/>, <paramref name="stop"/>). It shares the
    /// underlying stream: seek this source before reading from it again.</summary>
    public Stream Slice(long start, long stop)
    {
        stream.Position = start;
        return new SliceStream(stream, stop - start);
    }

    private sealed class SliceStream(Stream source, long length) : Stream
    {
        private long position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override int Read(byte[] target, int offset, int count) => Read(target.AsSpan(offset, count));
        public override int Read(Span<byte> target)
        {
            var read = source.Read(target[..(int)Math.Min(target.Length, length - position)]);
            position += read;
            return read;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] source, int offset, int count) => throw new NotSupportedException();
    }
}
