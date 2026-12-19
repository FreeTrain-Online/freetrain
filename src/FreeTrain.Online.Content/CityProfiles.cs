using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

public sealed record CityDefinitionSet(ImmutableArray<CityContentBinding> Bindings, ImmutableArray<CityStructureDefinition> Structures,
    ImmutableArray<CityRoadDefinition> Roads, ImmutableArray<CityGroundDefinition> Ground);

// Binds city structures, roads, land and support menus by type and implementation handler
// directly from typed prepared contribution records (no hard-coded GUID tables).
public static class CityProfiles
{
    public const string StadiumStructure = "freetrain.world.soccerstadium.StructureContributionImpl";

    private static readonly HashSet<string> SupportImplementations = new(StringComparer.Ordinal)
    {
        StadiumStructure,
        "freetrain.world.development.DevelopConfigurePlugin",
        "freetrain.world.soccerstadium.ContributionImpl",
    };

    private static bool IsCityContribution(PreparedDefinition d) =>
        d.Type is "commercial" or "varHeightBuilding" or "HalfVoxelStructure" or "road" or "land"
        || SupportImplementations.Contains(d.Implementation)
        || d.Id is "null-contrib" or "null-contrib-0:0";

    public static CityProfile Build(PreparedContentCatalog catalog, TerrainProfile terrain)
    {
        if (!terrain.Packs.Contains(new TerrainPack(catalog.PackId, catalog.Version)))
            throw new ArgumentException("City/terrain catalog mismatch.");
        var set = ReadDefinitions(catalog.PackId, catalog.Definitions, id => catalog.FindRenderRecipe(catalog.PackId, id));
        return new(terrain.Packs, set.Bindings, set.Structures, set.Roads, set.Ground, RoadExtensions(catalog.PackId, catalog.Definitions));
    }

    /// <summary>
    /// Binds the city definitions of one prepared pack without building a profile. Shared by
    /// <see cref="Build"/> and the authoring report so both read declarations identically.
    /// </summary>
    public static CityDefinitionSet ReadDefinitions(string packId, IReadOnlyCollection<PreparedDefinition> definitions,
        Func<string, RenderRecipe?> findRecipe)
    {
        var population = PopulationBindings.Build(definitions);
        var bindings = new List<CityContentBinding>();
        var structures = new List<CityStructureDefinition>();
        var roads = new List<CityRoadDefinition>();
        var ground = new List<CityGroundDefinition>();

        foreach (var d in definitions.Where(IsCityContribution))
        {
            var reference = new DefinitionReference(packId, d.Id, d.Id);
            var recipe = findRecipe(d.Id) ?? throw new ArgumentException("Missing city recipe binding.");
            if (recipe.Data.GetProperty("status").GetString() is not ("ready" or "source-diagnostic"))
                throw new ArgumentException("Unavailable city recipe.");

            var isTyped = !d.Declaration.TryGetProperty("children", out var childNodes);
            JsonElement[] children = isTyped ? [] : childNodes.EnumerateArray().ToArray();

            bool Flag(string name) => isTyped
                ? d.Declaration.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True
                : children.Any(n => n.GetProperty("tag").GetString() == name);

            string Str(string name, string fallback = "")
            {
                if (isTyped)
                    return d.Declaration.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : fallback;
                var node = children.SingleOrDefault(n => n.GetProperty("tag").GetString() == name);
                return node.ValueKind != JsonValueKind.Undefined ? node.GetProperty("text").GetString()! : fallback;
            }

            long LongVal(string name, long fallback = 0)
            {
                if (isTyped)
                {
                    if (!d.Declaration.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return fallback;
                    return v.ValueKind == JsonValueKind.Number ? v.GetInt64() : long.Parse(v.GetString()!, CultureInfo.InvariantCulture);
                }
                return long.Parse(Str(name, fallback.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
            }

            int IntVal(string name, int fallback = 0) => checked((int)LongVal(name, fallback));

            (int X, int Y) Pair(string name)
            {
                if (isTyped && d.Declaration.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() == 2)
                    return (arr[0].GetInt32(), arr[1].GetInt32());
                var parts = Str(name, "1,1").Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                if (parts.Length != 2) throw new ArgumentException($"Invalid city {name}.");
                return (parts[0], parts[1]);
            }

            var computer = Flag("computerCannotBuild");
            var player = Flag("playerCannotBuild");
            bindings.Add(new(reference, d.Type, d.Implementation, recipe.Handler, computer, player));
            population.TryGetValue(d.Id, out var pop);
            var price = LongVal("price", 0);

            var stadium = d.Type == "anonymous" && d.Implementation == StadiumStructure;
            if (d.Type is "commercial" or "varHeightBuilding" or "HalfVoxelStructure" || stadium)
            {
                var kind = stadium ? CityStructureKind.Stadium : d.Type switch
                {
                    "commercial" => CityStructureKind.Fixed,
                    "varHeightBuilding" => CityStructureKind.Variable,
                    _ => CityStructureKind.Half
                };
                if (recipe.Handler != (kind switch { CityStructureKind.Fixed or CityStructureKind.Stadium => "fixed-3d", CityStructureKind.Variable => "variable-height", _ => "half-voxel" }))
                    throw new ArgumentException("City structure recipe mismatch.");
                var (sx, sy) = Pair("size");
                var min = kind == CityStructureKind.Variable ? IntVal("minHeight", 1) : IntVal("height", 1);
                var max = kind == CityStructureKind.Variable ? IntVal("maxHeight", 1) : min;
                var variants = kind == CityStructureKind.Half ? recipe.Data.GetProperty("frames").EnumerateArray().Select(f =>
                {
                    var s = f.GetProperty("selector");
                    return new CityHalfVariant(s.GetProperty("direction").GetInt32(), 1 - s.GetProperty("side").GetInt32(), s.GetProperty("color").GetInt32());
                }).Distinct().ToImmutableArray() : ImmutableArray<CityHalfVariant>.Empty;
                var name = Str("name");
                if (string.IsNullOrEmpty(name)) name = Str("group");
                structures.Add(new(reference, kind, name, sx, sy, min, max, price, pop, computer, variants,
                    stadium ? IntVal("capacity", 0) : 0));
            }
            else if (d.Type == "road")
            {
                if (isTyped)
                {
                    roads.Add(new(reference, Str("style", "street"), Str("sidewalk", "shoulder"), IntVal("lanes", 2)));
                }
                else
                {
                    var style = children.Single(n => n.GetProperty("tag").GetString() == "style").GetProperty("attributes");
                    roads.Add(new(reference, style.GetProperty("name").GetString()!, style.GetProperty("sidewalk").GetString()!,
                        int.Parse(style.GetProperty("lanes").GetString()!, CultureInfo.InvariantCulture)));
                }
            }
            else if (d.Type == "land")
            {
                var (gx, gy) = Pair("grid");
                ground.Add(new(reference, recipe.Handler, price, gx, gy, pop, computer,
                    recipe.Handler == "random-land"
                        ? recipe.Data.GetProperty("fields").GetProperty("lands").EnumerateArray().Select(v => new DefinitionReference(packId, v.GetString()!, v.GetString()!)).ToImmutableArray()
                        : []));
            }
        }
        return new([.. bindings], [.. structures], [.. roads], [.. ground]);
    }

    private static readonly string[] roadExtensionKinds = ["roadAccessory", "DummyCar"];

    public static ImmutableArray<CityRoadExtension> RoadExtensions(string packId, IEnumerable<PreparedDefinition> definitions)
    {
        var all = definitions.ToArray();
        return [.. roadExtensionKinds.Select(type =>
            new CityRoadExtension(type,
                [.. all.Where(d => d.Type == type).Select(d => new DefinitionReference(packId, d.Id, d.Id))]))];
    }
}
