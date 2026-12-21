using System.Collections.Immutable;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

// Save 16 city heat: each Single buffer is one base64 string of Brotli-compressed,
// byte-plane-shuffled residuals of its exact bit patterns, so a save restores every
// bit (signed zero, subnormals) as JSON numbers did. ExAV keeps the same three
// float[,] fields in its uncompressed BinaryFormatter save (LandValue.cs); the
// decimal JSON of Save 15 cost up to ~12 bytes a cell and overflowed long games.
// Residuals: q and rho subtract the previous cell's bits (heat and conductivity vary
// smoothly along a column); back subtracts q's bits at the same cell, since back is
// the previous diffusion step's q. All arithmetic is on uint and wraps. Only saves
// use this form; snapshots and deltas keep JSON number arrays.
public static class HeatCodec
{
    public const int MaximumCells = WorldCreationProfile.MaxCells + 4 * WorldCreationProfile.MaxSide + 4;
    // Fixed so canonical saves are reproducible for one runtime's Brotli.
    private const int Quality = 5, Window = 22;
    public static int MaximumEncodedLength(int cells) =>
        checked((BrotliEncoder.GetMaxCompressedLength(checked(cells * 4)) + 2) / 3 * 4);

    public static string Encode(ReadOnlySpan<float> values, ReadOnlySpan<float> reference = default)
    {
        if (!reference.IsEmpty && reference.Length != values.Length) throw new ArgumentException("Heat reference length.");
        var n = values.Length;
        var bits = MemoryMarshal.Cast<float, uint>(values);
        var basis = MemoryMarshal.Cast<float, uint>(reference);
        var planes = new byte[checked(n * 4)];
        uint previous = 0;
        for (var i = 0; i < n; i++)
        {
            var residual = unchecked(bits[i] - (basis.IsEmpty ? previous : basis[i]));
            previous = bits[i];
            planes[i] = (byte)residual; planes[n + i] = (byte)(residual >> 8);
            planes[2 * n + i] = (byte)(residual >> 16); planes[3 * n + i] = (byte)(residual >> 24);
        }
        var compressed = new byte[BrotliEncoder.GetMaxCompressedLength(planes.Length)];
        if (!BrotliEncoder.TryCompress(planes, compressed, out var written, Quality, Window))
            throw new InvalidOperationException("Heat compression failed.");
        return Convert.ToBase64String(compressed, 0, written);
    }

    public static ImmutableArray<float> Decode(string text, int cells, ReadOnlySpan<float> reference = default)
    {
        if (cells < 0 || cells > MaximumCells || !reference.IsEmpty && reference.Length != cells ||
            text.Length > MaximumEncodedLength(cells)) throw new JsonException("Heat buffer limit.");
        byte[] compressed;
        try { compressed = Convert.FromBase64String(text); }
        catch (FormatException ex) { throw new JsonException("Heat buffer encoding.", ex); }
        // One spare byte detects output longer than the declared grid.
        var planes = new byte[checked(cells * 4 + 1)];
        if (!BrotliDecoder.TryDecompress(compressed, planes, out var written) || written != cells * 4)
            throw new JsonException("Heat buffer length.");
        var basis = MemoryMarshal.Cast<float, uint>(reference);
        var values = new float[cells];
        var bits = MemoryMarshal.Cast<float, uint>(values.AsSpan());
        uint previous = 0;
        for (var i = 0; i < cells; i++)
        {
            var residual = planes[i] | (uint)planes[cells + i] << 8 | (uint)planes[2 * cells + i] << 16 | (uint)planes[3 * cells + i] << 24;
            previous = bits[i] = unchecked(residual + (basis.IsEmpty ? previous : basis[i]));
        }
        return ImmutableCollectionsMarshal.AsImmutableArray(values);
    }
}

// Registered only on SaveCodec's options: the wire keeps CityHeatRead's number arrays.
internal sealed class SavedHeatConverter : JsonConverter<CityHeatRead>
{
    public override void Write(Utf8JsonWriter writer, CityHeatRead value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteNumber("horizontalSize", value.HorizontalSize);
        writer.WriteNumber("verticalSize", value.VerticalSize);
        writer.WriteString("q", HeatCodec.Encode(value.Q.AsSpan()));
        writer.WriteString("back", HeatCodec.Encode(value.Back.AsSpan(), value.Q.AsSpan()));
        writer.WriteString("rho", HeatCodec.Encode(value.Rho.AsSpan()));
        writer.WriteEndObject();
    }

    public override CityHeatRead Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Heat object.");
        int? h = null, v = null; string? q = null, back = null, rho = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName) throw new JsonException("Heat property.");
            var name = reader.GetString(); reader.Read();
            switch (name)
            {
                case "horizontalSize" when h == null: h = reader.GetInt32(); break;
                case "verticalSize" when v == null: v = reader.GetInt32(); break;
                case "q" when q == null: q = String(ref reader); break;
                case "back" when back == null: back = String(ref reader); break;
                case "rho" when rho == null: rho = String(ref reader); break;
                default: throw new JsonException("Heat property.");
            }
        }
        if (h is not { } horizontal || v is not { } vertical || q == null || back == null || rho == null ||
            horizontal is < 1 or > WorldCreationProfile.MaxSide || vertical is < 1 or > WorldCreationProfile.MaxSide)
            throw new JsonException("Heat object.");
        var cells = checked((horizontal + 2) * (vertical + 2));
        var heat = HeatCodec.Decode(q, cells);
        return new(horizontal, vertical, heat, HeatCodec.Decode(back, cells, heat.AsSpan()), HeatCodec.Decode(rho, cells));

        static string String(ref Utf8JsonReader reader) =>
            reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException("Heat buffer.");
    }
}
