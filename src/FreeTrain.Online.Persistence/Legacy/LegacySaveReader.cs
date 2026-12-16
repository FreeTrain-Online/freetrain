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

    public static LegacySaveDocument Read(Stream stream, LegacyReadLimits? limits = null)
    {
        limits ??= LegacyReadLimits.Default;
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > limits.FileBytes) throw new LegacySaveFormatException("fileLimit", limits.FileBytes);
            buffer.Write(chunk, 0, read);
        }
        return Read(buffer.ToArray(), limits);
    }

    public static LegacySaveDocument Read(byte[] data, LegacyReadLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        limits ??= LegacyReadLimits.Default;
        if (data.Length > limits.FileBytes) throw new LegacySaveFormatException("fileLimit", 0);
        if (data.Length < 2) throw new LegacySaveFormatException("truncated", 0);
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
            ? LegacySoapReader.Read(data, limits)
            : new LegacyNrbfReader(data, limits).Read();
    }
}
