using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

public sealed record SaveThumbnail(int Width, int Height, byte[] Pixels);
public sealed record SavePreview(string? Name, int Width, int Height, int Levels, string? Cash,
    string? AbsoluteMinute, int? Trains, int? Stations, SaveThumbnail? Thumbnail,
    string? Author = null, string? Description = null)
{
    internal static SavePreview? Read(Stream stream)
    {
        if (stream.Length > SaveCodec.MaximumBytes) return null;
        try
        {
            using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 32 });
            var root = document.RootElement;
            var map = Property(root, "map");
            var width = Integer(Property(map, "width"));
            var height = Integer(Property(map, "height"));
            var levels = Integer(Property(map, "levels"));
            if (Integer(Property(root, "saveVersion")) is not > 0 ||
                width is not (> 0 and <= WorldCreationProfile.MaxSide) ||
                height is not (> 0 and <= WorldCreationProfile.MaxSide) ||
                levels is not (> 0 and <= WorldCreationProfile.MaxLevels)) return null;

            var terrain = Property(root, "packedTerrain");
            var mixed = Property(root, "mixed");
            var accounts = Property(mixed, "accounts");
            var transactions = Property(accounts, "transactions");
            var last = Length(transactions) is > 0 and var count
                ? transactions[count - 1] : Property(Property(accounts, "baseline"), "last");
            var cash = Long(Property(last, "cashAfter")) ?? Long(Property(accounts, "initialCash"));
            var minute = Long(Property(Property(root, "clock"), "absoluteMinute"));
            var stations = Property(mixed, "stationGraph");
            return new(String(Property(terrain, "name")), width.Value, height.Value, levels.Value,
                cash?.ToString(CultureInfo.InvariantCulture),
                minute is >= 0 and <= GameTime.MaximumMinute ? minute.Value.ToString(CultureInfo.InvariantCulture) : null,
                Length(Property(Property(mixed, "fleet"), "trains")),
                Length(Property(stations, "buildings")),
                CreateThumbnail(root, map, terrain, mixed, stations, new(width.Value, height.Value, levels.Value)),
                String(Property(terrain, "author")), String(Property(terrain, "description")));
        }
        catch (JsonException) { return null; }
    }

    private enum Tile : byte { Low, High, Water, Road, Rail, Building, Station }

    private static SaveThumbnail? CreateThumbnail(JsonElement root, JsonElement map, JsonElement terrain,
        JsonElement mixed, JsonElement stations, WorldSpace space)
    {
        if (String(Property(map, "coordinateSystem")) != "hv") return null;
        var width = space.HorizontalSize;
        var height = space.VerticalSize;
        const int longestSide = 128;
        var scale = Math.Min(1d, (double)longestSide / Math.Max(width, height));
        var columns = Math.Max(1, (int)Math.Round(width * scale));
        var rows = Math.Max(1, (int)Math.Round(height * scale));
        var pixels = new byte[columns * rows];

        if (terrain.ValueKind != JsonValueKind.Undefined)
        {
            var packed = Property(terrain, "cells");
            var water = Integer(Property(terrain, "waterLevel"));
            if (String(Property(terrain, "encoding")) != PackedTerrain.Format || water is null ||
                packed.ValueKind != JsonValueKind.String || !packed.TryGetBytesFromBase64(out var cells) ||
                cells.Length != width * height) return null;
            for (var y = 0; y < rows; y++)
            for (var x = 0; x < columns; x++)
            {
                var cell = cells[(2 * y + 1) * height / (2 * rows) * width + (2 * x + 1) * width / (2 * columns)];
                var ground = cell & 63; // PackedTerrain stores ground in the low six bits.
                pixels[y * columns + x] = (byte)(ground < water ? Tile.Water : ground > water + 2 ? Tile.High : Tile.Low);
            }
        }

        void Mark(JsonElement position, Tile tile)
        {
            if (Integer(Property(position, "x")) is not int x || Integer(Property(position, "y")) is not int y ||
                x < -height || x >= width + height || y < 0 || y >= width + height) return;
            var cell = space.ToStorage(new(x, y, 0));
            if (cell.H < 0 || cell.H >= width || cell.V < 0 || cell.V >= height) return;
            var index = cell.V * rows / height * columns + cell.H * columns / width;
            pixels[index] = Math.Max(pixels[index], (byte)tile);
        }

        foreach (var rail in Items(Property(root, "rails"))) Mark(rail, Tile.Rail);
        foreach (var voxel in Items(Property(mixed, "voxels")))
        {
            var traffic = Property(voxel, "traffic");
            if (Property(traffic, "platform").ValueKind == JsonValueKind.Object) Mark(Property(voxel, "position"), Tile.Station);
            else if (Property(traffic, "rail").ValueKind == JsonValueKind.Object) Mark(Property(voxel, "position"), Tile.Rail);
            else if (Property(traffic, "road").ValueKind == JsonValueKind.Object) Mark(Property(voxel, "position"), Tile.Road);
        }
        foreach (var structure in Items(Property(Property(mixed, "city"), "structures"))) Mark(Property(structure, "location"), Tile.Building);
        foreach (var station in Items(Property(stations, "buildings"))) Mark(Property(station, "location"), Tile.Station);
        return new(columns, rows, pixels);
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
    private static int? Length(JsonElement element) => element.ValueKind == JsonValueKind.Array ? element.GetArrayLength() : null;
    private static IEnumerable<JsonElement> Items(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray() : [];
    private static string? String(JsonElement element) => element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    private static int? Integer(JsonElement element) =>
        element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var value) ? value : null;
    private static long? Long(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var number)) return number;
        return long.TryParse(String(element), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
