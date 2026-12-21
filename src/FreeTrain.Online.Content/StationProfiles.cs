using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

// Bind prepared station recipes and departure bells from typed records.
public static class StationProfiles
{
    public static StationProfile Build(PreparedContentCatalog catalog, TerrainProfile terrain) => Compose(catalog, [], terrain);

    /// <summary>The system pack's station art; station buildings and departure bells from every pack.</summary>
    internal static StationProfile Compose(PreparedContentCatalog catalog, IReadOnlyList<PreparedContentCatalog> optional,
        TerrainProfile terrain, List<ContentDiagnostic>? skipped = null)
    {
        if (new[] { catalog }.Concat(optional).Any(c => !terrain.Packs.Contains(new TerrainPack(c.PackId, c.Version))))
            throw new ArgumentException("Station/terrain catalog mismatch.");
        var definitions = new List<StationDefinition>();
        var bells = new List<StationBell>();
        foreach (var pack in new[] { catalog }.Concat(optional))
        {
            var tolerant = pack != catalog ? skipped : null;
            definitions.AddRange(Definitions(pack, tolerant));
            bells.AddRange(Bells(pack, tolerant));
        }
        return new(terrain.Packs, definitions, SystemArt(catalog), bells);
    }

    private static IEnumerable<T> Each<T>(PreparedContentCatalog catalog, string type, List<ContentDiagnostic>? skipped, Func<PreparedDefinition, T> read)
    {
        var result = new List<T>();
        foreach (var d in catalog.Definitions.Where(d => d.Type == type))
        {
            try { result.Add(read(d)); }
            catch (Exception e) when (skipped != null && ContentDiagnostic.Recoverable(e)) { skipped.Add(new(catalog.PackId, d.Id, "station", e.Message)); }
        }
        return result;
    }

    private static IEnumerable<StationDefinition> Definitions(PreparedContentCatalog catalog, List<ContentDiagnostic>? skipped)
    {
        DefinitionReference Ref(string id) => new(catalog.PackId, id, id);
        return Each(catalog, "station", skipped, d =>
        {
            if (d.Implementation != "freetrain.contributions.rail.StationContribution")
                throw new ArgumentException("Unsupported station implementation.");
            var r = catalog.FindRenderRecipe(catalog.PackId, d.Id)!;
            if (r.Handler != "fixed-3d" || r.Data.GetProperty("status").GetString() != "ready")
                throw new ArgumentException("Unavailable station art.");
            var f = r.Data.GetProperty("fields"); var size = f.GetProperty("size");
            long Number(string key) => f.TryGetProperty(key, out var v)
                ? (v.ValueKind == JsonValueKind.Number ? v.GetInt64() : long.Parse(v.GetString()!, CultureInfo.InvariantCulture))
                : 0;
            var name = ReadField(d.Declaration, "name");
            if (string.IsNullOrEmpty(name)) name = ReadField(d.Declaration, "group");
            var definition = new StationDefinition(Ref(d.Id), name, size[0].GetInt32(), size[1].GetInt32(),
                checked((int)Number("height")), Number("price"), checked((int)Number("operationCost")));
            if (skipped != null && (string.IsNullOrWhiteSpace(definition.Name) || definition.SizeX is < 1 or > 32 || definition.SizeY is < 1 or > 32 ||
                definition.Height is < 1 or > 32 || definition.Price < 0 || definition.OperationCost < 0))
                throw new ArgumentException("Station name, size, height or cost out of range.");
            return definition;
        });
    }

    private static List<StationArt> SystemArt(PreparedContentCatalog catalog)
    {
        DefinitionReference Ref(string id) => new(catalog.PackId, id, id);
        var art = new List<StationArt>();
        void Add(string id, StationArtKind kind, int index, PassageMaterial? material = null)
        {
            var r = catalog.FindRenderRecipe(catalog.PackId, id);
            if (r?.Handler != "source-geometry" || r.Data.GetProperty("status").GetString() is not ("ready" or "source-diagnostic"))
                throw new ArgumentException("Missing station geometry recipe.");
            var frames = r.Data.GetProperty("frames").EnumerateArray().Select(f =>
            {
                var rect = f.GetProperty("rectangle"); var anchor = f.GetProperty("anchor");
                var status = f.GetProperty("status").GetString();
                if (status is not ("ready" or "invalid-source-crop")) throw new ArgumentException("Invalid station art frame.");
                return new StationArtFrame(f.GetProperty("pictureId").GetString()!, rect[0].GetInt32(), rect[1].GetInt32(),
                    rect[2].GetInt32(), rect[3].GetInt32(), anchor[0].GetInt32(), anchor[1].GetInt32(), status == "invalid-source-crop");
            }).ToImmutableArray();
            art.Add(new(Ref(id), kind, index, material, frames));
        }
        for (var i = 0; i < 8; i++) Add($"system:thin-{i}", StationArtKind.Thin, i);
        for (var i = 0; i < 2; i++) Add($"system:fat-{i}", StationArtKind.WideCenter, i);
        Add("system:yard", StationArtKind.Yard, 0);
        foreach (var material in Enum.GetValues<PassageMaterial>())
        {
            var name = material.ToString().ToLowerInvariant();
            for (var i = 0; i < 14; i++) Add($"system:{name}-passage-{i}", StationArtKind.Passage, i, material);
            for (var i = 0; i < 32; i++) Add($"system:{name}-stair-{i}", StationArtKind.Stair, i, material);
        }
        return art;
    }

    private static IEnumerable<StationBell> Bells(PreparedContentCatalog catalog, List<ContentDiagnostic>? skipped)
    {
        DefinitionReference Ref(string id) => new(catalog.PackId, id, id);
        return Each(catalog, "trainDepartureBell", skipped, d =>
        {
            string sound;
            if (d.Declaration.TryGetProperty("soundHref", out var sh) && sh.ValueKind == JsonValueKind.String)
                sound = sh.GetString()!;
            else
                sound = d.Declaration.GetProperty("children").EnumerateArray().Single(n => n.GetProperty("tag").GetString() == "sound")
                    .GetProperty("attributes").GetProperty("href").GetString()!;
            if (string.IsNullOrWhiteSpace(sound) || sound.Contains('/') || sound.Contains('\\') || sound.Contains(':') || sound is "." or "..")
                throw new ArgumentException("Invalid departure bell resource.");
            var resource = catalog.BellResource(d.Id, sound);
            var bell = new StationBell(Ref(d.Id), ReadField(d.Declaration, "name"), resource.SourcePath, resource.Sha256, resource.MediaPath);
            if (string.IsNullOrWhiteSpace(bell.Name)) throw new ArgumentException("Unnamed departure bell.");
            return bell;
        });
    }

    private static string ReadField(JsonElement declaration, string tag, string fallback = "")
    {
        if (declaration.TryGetProperty(tag, out var direct) && direct.ValueKind == JsonValueKind.String)
            return direct.GetString()!;
        if (declaration.TryGetProperty("children", out var children))
        {
            var node = children.EnumerateArray().SingleOrDefault(n => n.GetProperty("tag").GetString() == tag);
            return node.ValueKind == JsonValueKind.Undefined ? fallback : node.GetProperty("text").GetString()!;
        }
        return fallback;
    }
}
