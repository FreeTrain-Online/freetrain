using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace FreeTrain.Online.Content.Loader;

public sealed record DecodedImage(int Width, int Height, byte[] Rgb, int ColorType);

public sealed record ColorMapEntry(byte Sr, byte Sg, byte Sb, byte Tr, byte Tg, byte Tb);

public sealed record SpriteEffect(string Kind, ColorMapEntry[]? Maps = null, (byte R, byte G, byte B)?[]? HueTargets = null)
{
    public static SpriteEffect Simple { get; } = new("simple");
}

/// <summary>
/// Pure managed BMP/PNG decoder and deterministic RGBA8 PNG encoder matching ExAV pixel semantics:
/// color-key transparency from top-left pixel after automatic night transform.
/// </summary>
public static class PluginImageCodec
{
    public const int MaxDimension = 4096;
    public const int MaxPixels = 4_000_000;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static bool IsPng(ReadOnlySpan<byte> data) => data.Length >= 8 && data[..8].SequenceEqual(PngSignature);

    public static DecodedImage DecodeAuto(ReadOnlySpan<byte> data, bool requireRgb8Png = false, string owner = "image")
    {
        if (IsPng(data)) return DecodePng(data, requireRgb8Png, owner);
        if (requireRgb8Png) throw new InvalidDataException($"{owner}: expected 8-bit RGB PNG (BMP is not accepted for authored plugins).");
        return DecodeBmp(data, owner);
    }

    public static DecodedImage DecodePng(ReadOnlySpan<byte> data, bool requireRgb8 = false, string owner = "image")
    {
        if (!IsPng(data)) throw new InvalidDataException($"{owner}: invalid PNG signature.");
        var pos = 8;
        int width = 0, height = 0, bitDepth = 0, colorType = -1;
        var seenIhdr = false;
        var seenIend = false;
        using var idat = new MemoryStream();
        while (pos + 12 <= data.Length)
        {
            var len = BinaryPrimitives.ReadInt32BigEndian(data.Slice(pos, 4));
            if (len < 0 || pos + 12 + len > data.Length) throw new InvalidDataException($"{owner}: truncated PNG chunk.");
            var typeSpan = data.Slice(pos + 4, 4);
            var payload = data.Slice(pos + 8, len);
            var expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos + 8 + len, 4));
            var actualCrc = Crc32(data.Slice(pos + 4, 4 + len));
            if (actualCrc != expectedCrc) throw new InvalidDataException($"{owner}: PNG chunk CRC mismatch.");
            var kind = Encoding.ASCII.GetString(typeSpan);
            pos += 12 + len;
            if (!seenIhdr)
            {
                if (kind != "IHDR" || len != 13) throw new InvalidDataException($"{owner}: PNG must start with IHDR.");
                width = BinaryPrimitives.ReadInt32BigEndian(payload.Slice(0, 4));
                height = BinaryPrimitives.ReadInt32BigEndian(payload.Slice(4, 4));
                bitDepth = payload[8];
                colorType = payload[9];
                var compression = payload[10];
                var filter = payload[11];
                var interlace = payload[12];
                if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension || (long)width * height > MaxPixels)
                    throw new InvalidDataException($"{owner}: PNG dimensions {width}x{height} out of bounds.");
                if (bitDepth != 8 || compression != 0 || filter != 0 || interlace != 0)
                    throw new InvalidDataException($"{owner}: unsupported PNG encoding (bitDepth={bitDepth}, interlace={interlace}).");
                if (requireRgb8 && colorType != 2)
                    throw new InvalidDataException($"{owner}: PNG must be 8-bit RGB (color type 2) without alpha channel (got color type {colorType}).");
                if (colorType is not (2 or 6))
                    throw new InvalidDataException($"{owner}: unsupported PNG color type {colorType} (expected 2 or 6).");
                seenIhdr = true;
            }
            else if (kind == "IDAT")
            {
                idat.Write(payload);
            }
            else if (kind == "IEND")
            {
                seenIend = true;
                break;
            }
        }
        if (!seenIhdr || !seenIend) throw new InvalidDataException($"{owner}: incomplete PNG file.");

        var bpp = colorType == 2 ? 3 : 4;
        var rowBytes = width * bpp;
        var expectedRawLen = (long)height * (1 + rowBytes);
        idat.Position = 0;
        var raw = new byte[expectedRawLen];
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        {
            var offset = 0;
            while (offset < raw.Length)
            {
                var read = zlib.Read(raw, offset, raw.Length - offset);
                if (read == 0) break;
                offset += read;
            }
            if (offset != raw.Length || zlib.ReadByte() != -1)
                throw new InvalidDataException($"{owner}: PNG IDAT stream length mismatch.");
        }

        var rgb = new byte[width * height * 3];
        var prev = new byte[rowBytes];
        var curr = new byte[rowBytes];
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * (1 + rowBytes);
            var filter = raw[rowStart];
            for (var i = 0; i < rowBytes; i++)
            {
                var xByte = raw[rowStart + 1 + i];
                var a = i >= bpp ? curr[i - bpp] : (byte)0;
                var b = prev[i];
                var c = i >= bpp ? prev[i - bpp] : (byte)0;
                curr[i] = filter switch
                {
                    0 => xByte,
                    1 => (byte)((xByte + a) & 0xFF),
                    2 => (byte)((xByte + b) & 0xFF),
                    3 => (byte)((xByte + ((a + b) >> 1)) & 0xFF),
                    4 => (byte)((xByte + Paeth(a, b, c)) & 0xFF),
                    _ => throw new InvalidDataException($"{owner}: invalid PNG filter {filter}.")
                };
            }
            var dstRow = y * width * 3;
            if (bpp == 3)
            {
                Buffer.BlockCopy(curr, 0, rgb, dstRow, rowBytes);
            }
            else
            {
                for (var x = 0; x < width; x++)
                {
                    rgb[dstRow + x * 3] = curr[x * 4];
                    rgb[dstRow + x * 3 + 1] = curr[x * 4 + 1];
                    rgb[dstRow + x * 3 + 2] = curr[x * 4 + 2];
                }
            }
            (prev, curr) = (curr, prev);
        }
        return new DecodedImage(width, height, rgb, colorType);
    }

    public static (int Width, int Height, byte[] Rgba) DecodePngRgba(ReadOnlySpan<byte> data, string owner = "image")
    {
        if (!IsPng(data)) throw new InvalidDataException($"{owner}: invalid PNG signature.");
        var pos = 8;
        int width = 0, height = 0, bitDepth = 0, colorType = -1;
        var seenIhdr = false;
        var seenIend = false;
        using var idat = new MemoryStream();
        while (pos + 12 <= data.Length)
        {
            var len = BinaryPrimitives.ReadInt32BigEndian(data.Slice(pos, 4));
            if (len < 0 || pos + 12 + len > data.Length) throw new InvalidDataException($"{owner}: truncated PNG chunk.");
            var typeSpan = data.Slice(pos + 4, 4);
            var payload = data.Slice(pos + 8, len);
            var expectedCrc = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(pos + 8 + len, 4));
            var actualCrc = Crc32(data.Slice(pos + 4, 4 + len));
            if (actualCrc != expectedCrc) throw new InvalidDataException($"{owner}: PNG chunk CRC mismatch.");
            var kind = Encoding.ASCII.GetString(typeSpan);
            pos += 12 + len;
            if (!seenIhdr)
            {
                if (kind != "IHDR" || len != 13) throw new InvalidDataException($"{owner}: PNG must start with IHDR.");
                width = BinaryPrimitives.ReadInt32BigEndian(payload.Slice(0, 4));
                height = BinaryPrimitives.ReadInt32BigEndian(payload.Slice(4, 4));
                bitDepth = payload[8];
                colorType = payload[9];
                var compression = payload[10];
                var filter = payload[11];
                var interlace = payload[12];
                if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension || (long)width * height > MaxPixels)
                    throw new InvalidDataException($"{owner}: PNG dimensions {width}x{height} out of bounds.");
                if (bitDepth != 8 || compression != 0 || filter != 0 || interlace != 0)
                    throw new InvalidDataException($"{owner}: unsupported PNG encoding (bitDepth={bitDepth}, interlace={interlace}).");
                if (colorType is not (2 or 6))
                    throw new InvalidDataException($"{owner}: unsupported PNG color type {colorType} (expected 2 or 6).");
                seenIhdr = true;
            }
            else if (kind == "IDAT")
            {
                idat.Write(payload);
            }
            else if (kind == "IEND")
            {
                seenIend = true;
                break;
            }
        }
        if (!seenIhdr || !seenIend) throw new InvalidDataException($"{owner}: incomplete PNG file.");

        var bpp = colorType == 2 ? 3 : 4;
        var rowBytes = width * bpp;
        var expectedRawLen = (long)height * (1 + rowBytes);
        idat.Position = 0;
        var raw = new byte[expectedRawLen];
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        {
            var offset = 0;
            while (offset < raw.Length)
            {
                var read = zlib.Read(raw, offset, raw.Length - offset);
                if (read == 0) break;
                offset += read;
            }
            if (offset != raw.Length || zlib.ReadByte() != -1)
                throw new InvalidDataException($"{owner}: PNG IDAT stream length mismatch.");
        }

        var rgba = new byte[width * height * 4];
        var prev = new byte[rowBytes];
        var curr = new byte[rowBytes];
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * (1 + rowBytes);
            var filter = raw[rowStart];
            for (var i = 0; i < rowBytes; i++)
            {
                var xByte = raw[rowStart + 1 + i];
                var a = i >= bpp ? curr[i - bpp] : (byte)0;
                var b = prev[i];
                var c = i >= bpp ? prev[i - bpp] : (byte)0;
                curr[i] = filter switch
                {
                    0 => xByte,
                    1 => (byte)((xByte + a) & 0xFF),
                    2 => (byte)((xByte + b) & 0xFF),
                    3 => (byte)((xByte + ((a + b) >> 1)) & 0xFF),
                    4 => (byte)((xByte + Paeth(a, b, c)) & 0xFF),
                    _ => throw new InvalidDataException($"{owner}: invalid PNG filter {filter}.")
                };
            }
            var dstRow = y * width * 4;
            if (bpp == 4)
            {
                Buffer.BlockCopy(curr, 0, rgba, dstRow, rowBytes);
            }
            else
            {
                for (var x = 0; x < width; x++)
                {
                    rgba[dstRow + x * 4] = curr[x * 3];
                    rgba[dstRow + x * 4 + 1] = curr[x * 3 + 1];
                    rgba[dstRow + x * 4 + 2] = curr[x * 3 + 2];
                    rgba[dstRow + x * 4 + 3] = 255;
                }
            }
            (prev, curr) = (curr, prev);
        }
        return (width, height, rgba);
    }

    public static DecodedImage DecodeBmp(ReadOnlySpan<byte> data, string owner = "bitmap")
    {
        if (data.Length < 54 || data[0] != (byte)'B' || data[1] != (byte)'M')
            throw new InvalidDataException($"{owner}: invalid BMP signature.");
        var pixelOffset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(10, 4));
        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(14, 4));
        if (headerSize < 40 || 14 + headerSize > data.Length)
            throw new InvalidDataException($"{owner}: unsupported BMP header size {headerSize}.");
        var width = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(18, 4));
        var signedHeight = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(22, 4));
        var topDown = signedHeight < 0;
        var height = Math.Abs(signedHeight);
        var planes = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(26, 2));
        var bpp = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28, 2));
        var compression = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(30, 4));
        var colorsUsed = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(46, 4));
        if (planes != 1 || compression != 0 || bpp is not (4 or 8 or 16 or 24 or 32))
            throw new InvalidDataException($"{owner}: unsupported BMP format (bpp={bpp}, compression={compression}).");
        if (width <= 0 || height <= 0 || width > MaxDimension || height > MaxDimension || (long)width * height > MaxPixels)
            throw new InvalidDataException($"{owner}: BMP dimensions {width}x{height} out of bounds.");

        byte[]? palette = null;
        if (bpp <= 8)
        {
            var count = colorsUsed > 0 ? colorsUsed : (1 << bpp);
            var palStart = 14 + headerSize;
            if (palStart + count * 4 > data.Length) throw new InvalidDataException($"{owner}: truncated BMP palette.");
            palette = new byte[count * 3];
            for (var i = 0; i < count; i++)
            {
                palette[i * 3] = data[palStart + i * 4 + 2];
                palette[i * 3 + 1] = data[palStart + i * 4 + 1];
                palette[i * 3 + 2] = data[palStart + i * 4];
            }
        }

        var stride = ((width * bpp + 31) / 32) * 4;
        if (pixelOffset < 0 || (long)pixelOffset + (long)stride * height > data.Length)
            throw new InvalidDataException($"{owner}: truncated BMP pixel data.");

        var rgb = new byte[width * height * 3];
        for (var row = 0; row < height; row++)
        {
            var srcRow = pixelOffset + (topDown ? row : (height - 1 - row)) * stride;
            var dstRow = row * width * 3;
            switch (bpp)
            {
                case 4:
                    for (var x = 0; x < width; x++)
                    {
                        var b = data[srcRow + (x >> 1)];
                        var idx = (x & 1) == 0 ? (b >> 4) : (b & 0x0F);
                        if (idx * 3 + 2 >= palette!.Length) throw new InvalidDataException($"{owner}: BMP palette index out of range.");
                        rgb[dstRow + x * 3] = palette[idx * 3];
                        rgb[dstRow + x * 3 + 1] = palette[idx * 3 + 1];
                        rgb[dstRow + x * 3 + 2] = palette[idx * 3 + 2];
                    }
                    break;
                case 8:
                    for (var x = 0; x < width; x++)
                    {
                        var idx = data[srcRow + x];
                        if (idx * 3 + 2 >= palette!.Length) throw new InvalidDataException($"{owner}: BMP palette index out of range.");
                        rgb[dstRow + x * 3] = palette[idx * 3];
                        rgb[dstRow + x * 3 + 1] = palette[idx * 3 + 1];
                        rgb[dstRow + x * 3 + 2] = palette[idx * 3 + 2];
                    }
                    break;
                case 16:
                    for (var x = 0; x < width; x++)
                    {
                        var v = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(srcRow + x * 2, 2));
                        rgb[dstRow + x * 3] = (byte)(((v >> 10) & 31) * 255 / 31);
                        rgb[dstRow + x * 3 + 1] = (byte)(((v >> 5) & 31) * 255 / 31);
                        rgb[dstRow + x * 3 + 2] = (byte)((v & 31) * 255 / 31);
                    }
                    break;
                case 24:
                    for (var x = 0; x < width; x++)
                    {
                        rgb[dstRow + x * 3] = data[srcRow + x * 3 + 2];
                        rgb[dstRow + x * 3 + 1] = data[srcRow + x * 3 + 1];
                        rgb[dstRow + x * 3 + 2] = data[srcRow + x * 3];
                    }
                    break;
                case 32:
                    for (var x = 0; x < width; x++)
                    {
                        rgb[dstRow + x * 3] = data[srcRow + x * 4 + 2];
                        rgb[dstRow + x * 3 + 1] = data[srcRow + x * 4 + 1];
                        rgb[dstRow + x * 3 + 2] = data[srcRow + x * 4];
                    }
                    break;
            }
        }
        return new DecodedImage(width, height, rgb, 2);
    }

    public static byte[] EncodeRgbaPng(int width, int height, ReadOnlySpan<byte> rgba)
    {
        var rowLen = width * 4;
        var raw = new byte[height * (1 + rowLen)];
        for (var y = 0; y < height; y++)
        {
            var dst = y * (1 + rowLen);
            raw[dst] = 0; // filter 0
            rgba.Slice(y * rowLen, rowLen).CopyTo(raw.AsSpan(dst + 1, rowLen));
        }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(raw, 0, raw.Length);

        using var ms = new MemoryStream();
        ms.Write(PngSignature);
        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.Slice(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.Slice(4, 4), height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // RGBA
        ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        WriteChunk(ms, "IHDR"u8, ihdr);
        WriteChunk(ms, "IDAT"u8, compressed.ToArray());
        WriteChunk(ms, "IEND"u8, []);
        return ms.ToArray();
    }

    public static (byte R, byte G, byte B) NightColor(byte r, byte g, byte b) => (r, g, b) switch
    {
        (8, 0, 0) => (255, 8, 8),
        (0, 8, 0) => (252, 243, 148),
        (0, 0, 8) => (255, 227, 99),
        _ => ((byte)(r >> 2), (byte)(g >> 2), (byte)(b >> 2))
    };

    public static void ApplyBundledAdaptations(string canonicalPath, byte[] rgb, int width, int height)
    {
        // Exact ExAV parity adaptations (see doc/plugin-authoring.md & content/README.md).
        if (canonicalPath.EndsWith("core/res/EmptyChip.bmp", StringComparison.OrdinalIgnoreCase) ||
            canonicalPath.EndsWith("core/res/EmptyChip_n.bmp", StringComparison.OrdinalIgnoreCase))
        {
            var isDay = canonicalPath.EndsWith("EmptyChip.bmp", StringComparison.OrdinalIgnoreCase);
            var c0 = isDay ? ((byte)219, (byte)195, (byte)131) : ((byte)55, (byte)49, (byte)33);
            var c1 = isDay ? ((byte)255, (byte)255, (byte)255) : ((byte)64, (byte)64, (byte)64);
            byte kr = rgb[0], kg = rgb[1], kb = rgb[2];
            for (var y = 0; y < Math.Min(16, height); y++)
            {
                for (var x = 0; x < Math.Min(64, width); x++)
                {
                    var idx = (y * width + x) * 3;
                    if (rgb[idx] != kr || rgb[idx + 1] != kg || rgb[idx + 2] != kb)
                    {
                        var c = x < 32 ? c0 : c1;
                        rgb[idx] = c.Item1; rgb[idx + 1] = c.Item2; rgb[idx + 2] = c.Item3;
                    }
                }
            }
        }
        else if (canonicalPath.EndsWith("org.kohsuke.freetrain.structure.eshi/yosinoya2.png", StringComparison.OrdinalIgnoreCase) ||
                 canonicalPath.EndsWith("org.kohsuke.freetrain.structure.eshi/yosinoya2.bmp", StringComparison.OrdinalIgnoreCase))
        {
            byte kr = rgb[0], kg = rgb[1], kb = rgb[2];
            ReadOnlySpan<(int X, int Y)> fixes =
            [
                (37, 15), (38, 15), (37, 16), (38, 16), (37, 17), (38, 17),
                (28, 18), (28, 19), (28, 21), (28, 22), (38, 40)
            ];
            foreach (var (x, y) in fixes)
            {
                if (x < width && y < height)
                {
                    var idx = (y * width + x) * 3;
                    rgb[idx] = kr; rgb[idx + 1] = kg; rgb[idx + 2] = kb;
                }
            }
        }
    }

    public static byte[] BuildSurface(ReadOnlySpan<byte> rgb, int width, int height, bool automaticNight)
    {
        var count = width * height;
        var rgba = new byte[count * 4];
        var (kr, kg, kb) = automaticNight ? NightColor(rgb[0], rgb[1], rgb[2]) : (rgb[0], rgb[1], rgb[2]);
        for (var i = 0; i < count; i++)
        {
            var si = i * 3;
            var (r, g, b) = automaticNight ? NightColor(rgb[si], rgb[si + 1], rgb[si + 2]) : (rgb[si], rgb[si + 1], rgb[si + 2]);
            var di = i * 4;
            if (r == kr && g == kg && b == kb)
            {
                rgba[di] = 0; rgba[di + 1] = 0; rgba[di + 2] = 0; rgba[di + 3] = 0;
            }
            else
            {
                rgba[di] = r; rgba[di + 1] = g; rgba[di + 2] = b; rgba[di + 3] = 255;
            }
        }
        return rgba;
    }

    public static byte[] ApplyEffect(ReadOnlySpan<byte> rgba, SpriteEffect effect, bool night)
    {
        if (effect.Kind == "simple") return rgba.ToArray();
        var result = rgba.ToArray();
        if (effect.Kind == "color-map" && effect.Maps is { Length: > 0 } maps)
        {
            // Native translateColor scans backwards; night duplicates first, authored colors last.
            var table = new List<(byte Sr, byte Sg, byte Sb, byte Tr, byte Tg, byte Tb)>(night ? maps.Length * 2 : maps.Length);
            if (night)
            {
                foreach (var m in maps)
                {
                    var s = NightColor(m.Sr, m.Sg, m.Sb);
                    var t = NightColor(m.Tr, m.Tg, m.Tb);
                    table.Add((s.R, s.G, s.B, t.R, t.G, t.B));
                }
            }
            foreach (var m in maps) table.Add((m.Sr, m.Sg, m.Sb, m.Tr, m.Tg, m.Tb));

            for (var i = 0; i < result.Length; i += 4)
            {
                if (result[i + 3] == 0) continue;
                byte r = result[i], g = result[i + 1], b = result[i + 2];
                for (var t = table.Count - 1; t >= 0; t--)
                {
                    var e = table[t];
                    if (r == e.Sr && g == e.Sg && b == e.Sb)
                    {
                        result[i] = e.Tr; result[i + 1] = e.Tg; result[i + 2] = e.Tb;
                        break;
                    }
                }
            }
            return result;
        }
        if (effect.Kind == "hue" && effect.HueTargets is { Length: 3 } targets)
        {
            for (var i = 0; i < result.Length; i += 4)
            {
                if (result[i + 3] == 0) continue;
                byte r = result[i], g = result[i + 1], b = result[i + 2];
                for (var ch = 0; ch < 3; ch++)
                {
                    if (targets[ch] is not { } target) continue;
                    if (target.R == 0 && target.G == 0 && target.B == 0) continue;
                    var primary = ch == 0 ? r : ch == 1 ? g : b;
                    if (primary == 0) continue;
                    var othersZero = ch switch { 0 => g == 0 && b == 0, 1 => r == 0 && b == 0, _ => r == 0 && g == 0 };
                    if (!othersZero) continue;
                    result[i] = (byte)((target.R * primary) >> 8);
                    result[i + 1] = (byte)((target.G * primary) >> 8);
                    result[i + 2] = (byte)((target.B * primary + 255) >> 8);
                    break;
                }
            }
            return result;
        }
        return result;
    }

    public static string[] BuildAlphaRows(ReadOnlySpan<byte> rgba, int sheetWidth, int x, int y, int w, int h)
    {
        var rows = new string[h];
        var chars = new char[w];
        for (var ry = 0; ry < h; ry++)
        {
            var rowBase = ((y + ry) * sheetWidth + x) * 4;
            for (var rx = 0; rx < w; rx++)
                chars[rx] = rgba[rowBase + rx * 4 + 3] == 0 ? '0' : '1';
            rows[ry] = new string(chars);
        }
        return rows;
    }

    private static byte Paeth(byte a, byte b, byte c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static void WriteChunk(Stream ms, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        Span<byte> lenBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lenBytes, payload.Length);
        ms.Write(lenBytes);
        ms.Write(type);
        ms.Write(payload);
        var crc = Crc32(type, payload);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        ms.Write(crcBytes);
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    public static uint Crc32(ReadOnlySpan<byte> data) => Crc32(data, []);

    private static uint Crc32(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
    {
        var c = 0xffffffffu;
        foreach (var b in first) c = CrcTable[(c ^ b) & 0xff] ^ (c >> 8);
        foreach (var b in second) c = CrcTable[(c ^ b) & 0xff] ^ (c >> 8);
        return c ^ 0xffffffffu;
    }
}
