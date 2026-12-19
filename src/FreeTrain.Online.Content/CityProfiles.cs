using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

// Binds city structures, roads, land and support menus by type and implementation handler
// directly from typed prepared contribution records (no hard-coded GUID tables).
public static class CityProfiles
{
    public const string StadiumStructure = "freetrain.world.soccerstadium.StructureContributionImpl";

    private static readonly HashSet<string> SupportImplementations = new(StringComparer.Ordinal)
    {
        StadiumStructure,
        "freetrain.world.development.DevelopConfigurePlugin",
        "freetrain.world.development.LandValueInspectorPlugin",
        "freetrain.world.road.accessory.MenuContributionImpl",
        "freetrain.world.road.dummycar.MenuContributionImpl",
        "freetrain.world.structs.hv.MenuContributionImpl",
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
        var population = PopulationBindings.Build(catalog);
        var bindings = new List<CityContentBinding>();
        var structures = new List<CityStructureDefinition>();
        var roads = new List<CityRoadDefinition>();
        var ground = new List<CityGroundDefinition>();

        foreach (var d in catalog.Definitions.Where(IsCityContribution))
        {
            var reference = new DefinitionReference(catalog.PackId, d.Id, d.Id);
            var recipe = catalog.FindRenderRecipe(catalog.PackId, d.Id) ?? throw new ArgumentException("Missing city recipe binding.");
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
                        ? recipe.Data.GetProperty("fields").GetProperty("lands").EnumerateArray().Select(v => new DefinitionReference(catalog.PackId, v.GetString()!, v.GetString()!)).ToImmutableArray()
                        : []));
            }
        }
        return new(terrain.Packs, bindings, structures, roads, ground, RoadExtensions(catalog.PackId, catalog.Factories, catalog.Definitions));
    }

    private static readonly (string Type, string Implementation, string Menu)[] roadExtensionKinds = [
        ("roadAccessory", "freetrain.world.road.accessory.RoadAccessoryContribution", "freetrain.world.road.accessory.MenuContributionImpl"),
        ("DummyCar", "freetrain.world.road.dummycar.DummyCarContribution", "freetrain.world.road.dummycar.MenuContributionImpl")];

    public static ImmutableArray<CityRoadExtension> RoadExtensions(string packId, IEnumerable<PreparedDefinition> factories,
        IEnumerable<PreparedDefinition> definitions)
    {
        var all = definitions.ToArray();
        var registered = factories.ToArray();
        static string? Child(PreparedDefinition d, string tag, string? attribute = null)
        {
            if (d.Declaration.TryGetProperty("children", out var children))
            {
                var node = children.EnumerateArray().FirstOrDefault(n => n.GetProperty("tag").GetString() == tag);
                if (node.ValueKind == JsonValueKind.Undefined) return null;
                return attribute == null ? node.GetProperty("text").GetString()
                    : node.GetProperty("attributes").TryGetProperty(attribute, out var value) ? value.GetString() : null;
            }
            if (tag == "name" && d.Declaration.TryGetProperty("targetName", out var tn)) return tn.GetString();
            if (tag == "implementation" && attribute == "name" && d.Declaration.TryGetProperty("targetImplementation", out var ti)) return ti.GetString();
            if (tag == "class" && attribute == "name") return d.Implementation;
            return null;
        }
        return [.. roadExtensionKinds.Select(k =>
        {
            var factory = registered.Where(d => d.Type == "contribution" && Child(d, "name") == k.Type && Child(d, "implementation", "name") == k.Implementation).ToArray();
            var menu = all.Where(d => d.Type == "menu" && (d.Implementation == k.Menu || Child(d, "class", "name") == k.Menu)).ToArray();
            if (factory.Length != 1 || menu.Length != 1) throw new ArgumentException("Road extension registration changed.");
            return new CityRoadExtension(k.Type, factory[0].Id, new(packId, menu[0].Id, menu[0].Id),
                [.. all.Where(d => d.Type == k.Type).Select(d => new DefinitionReference(packId, d.Id, d.Id))]);
        })];
    }
}
