namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>Reads an ExAV <c>.ftgd</c>/<c>.ftgt</c> save into an inert graph (P10-02).
/// <para>ExAV's <c>MainWindow.loadGame</c> reads a two-byte wrapper, then two formatter graphs
/// (BGM, World). This reader activates no CLR type, binder, surrogate or callback; it only
/// decodes records within <see cref="LegacyReadLimits"/>. Every rejection is a
/// <see cref="LegacySaveFormatException"/> with a stable code and byte offset.</para></summary>
public static class LegacySaveReader
{
    /// <summary>Code for a BZ-wrapped save (P10-01 D6 amendment, IMPORT-F04).</summary>
    public const string BzipUnsupported = "bzipWrapperUnsupported";
    public const string StretchGoal = "STRETCH-OG-SAVES";

    public static LegacySaveDocument Read(byte[] data, LegacyReadLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Read(new MemoryStream(data, writable: false), limits);
    }

    /// <summary>Reads the whole of a seekable <paramref name="stream"/>. The file is decoded as it is read and
    /// never held in memory; the caller keeps the stream.</summary>
    public static LegacySaveDocument Read(Stream stream, LegacyReadLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        limits ??= LegacyReadLimits.Default;
        var source = new LegacyByteSource(stream);
        if (source.Length > limits.FileBytes) throw new LegacySaveFormatException("fileLimit", 0);
        if (source.Length < 2) throw new LegacySaveFormatException("truncated", 0);
        var data = source.Peek((int)Math.Min(3, source.Length));
        if (data[0] == (byte)'B' && data[1] == (byte)'Z')
            // ExAV recognises BZ but its decompression is commented out (YZ_20081119_DELETED), and no
            // in-scope build writes it (IMPORT-F04). The owner moved BZ to STRETCH-OG-SAVES.
            throw new LegacySaveFormatException(BzipUnsupported, 0,
                detail: $"BZ-compressed saves are not supported until {StretchGoal}");
        if (data[0] != (byte)'U' || data[1] != (byte)'C')
            // ExAV consumes any two bytes; the port recognises its wrapper explicitly (SAVE-001).
            throw new LegacySaveFormatException("unsupportedWrapper", 0);
        // ExAV picks the formatter from the exact ".ftgd" extension, so a renamed binary save
        // fails as SOAP (IMPORT-F03). The port decides from the content instead: a binary graph
        // starts with its SerializationHeader record (0), a SOAP graph with XML.
        return data.Length > 2 && data[2] != 0
            ? LegacySoapReader.Read(source, limits)
            : new LegacyNrbfReader(source, limits).Read();
    }
}
