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

    public static CityProfile Build(PreparedContentCatalog catalog, TerrainProfile terrain) => Compose(catalog, [], terrain);

    /// <summary>
    /// City definitions from every pack, the system pack's first. GenericStructure children are ordinary
    /// commercial and variable-height records, so they bind here unchanged; their parent is not a city
    /// structure. An optional definition that cannot run is reported in <paramref name="skipped"/>.
    /// Road accessories have no port handler, so optional ones are never registered.
    /// </summary>
    internal static CityProfile Compose(PreparedContentCatalog system, IReadOnlyList<PreparedContentCatalog> optional,
        TerrainProfile terrain, List<ContentDiagnostic>? skipped = null, Func<DefinitionReference, bool>? dummyCarBound = null)
    {
        var all = new[] { system }.Concat(optional).ToArray();
        if (all.Any(c => !terrain.Packs.Contains(new TerrainPack(c.PackId, c.Version))))
            throw new ArgumentException("City/terrain catalog mismatch.");
        // ExAV binds by contribution ID only: a random land may select another pack's static land.
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var c in all) foreach (var d in c.Definitions) owners.TryAdd(d.Id, c.PackId);
        var bindings = new List<CityContentBinding>();
        var structures = new List<CityStructureDefinition>();
        var roads = new List<CityRoadDefinition>();
        var ground = new List<CityGroundDefinition>();
        foreach (var c in all)
        {
            var set = ReadDefinitions(c.PackId, c.Definitions, id => c.FindRenderRecipe(c.PackId, id),
                id => owners.GetValueOrDefault(id, c.PackId), c == system ? null : skipped);
            bindings.AddRange(set.Bindings); structures.AddRange(set.Structures); roads.AddRange(set.Roads); ground.AddRange(set.Ground);
        }
        if (skipped != null)
        {
            // A random land is only valid when every selection is a bound static land.
            var statics = ground.Where(g => g.Handler == "land-0d").Select(g => g.Reference).ToHashSet();
            foreach (var invalid in ground.Where(g => g.Handler == "random-land" && g.Reference.PackId != system.PackId &&
                g.Selections.Any(r => !statics.Contains(r))).ToArray())
            {
                ground.Remove(invalid);
                bindings.RemoveAll(b => b.Reference == invalid.Reference);
                skipped.Add(new(invalid.Reference.PackId, invalid.Reference.ContributionId, "city", "Random land selects an unbound static land."));
            }
        }
        var extensions = RoadExtensions(system.PackId, system.Definitions).ToList();
        var dummyCars = extensions.FindIndex(e => e.SourceType == "DummyCar");
        foreach (var c in optional)
        {
            var cars = c.Definitions.Where(d => d.Type == "DummyCar").Select(d => new DefinitionReference(c.PackId, d.Id, d.Id))
                .Where(r => dummyCarBound?.Invoke(r) ?? true);
            extensions[dummyCars] = extensions[dummyCars] with { Definitions = [.. extensions[dummyCars].Definitions, .. cars] };
        }
        return new(terrain.Packs, bindings, structures, roads, ground, extensions, system.PackId);
    }

    /// <summary>
    /// Binds the city definitions of one prepared pack without building a profile. Shared by
    /// <see cref="Compose"/> and the authoring report so both read declarations identically.
    /// </summary>
    /// <param name="ownerOf">The pack owning a contribution ID that a random land selects; defaults to <paramref name="packId"/>.</param>
    /// <param name="skipped">When given, a definition that fails to bind is reported here instead of thrown.</param>
    public static CityDefinitionSet ReadDefinitions(string packId, IReadOnlyCollection<PreparedDefinition> definitions,
        Func<string, RenderRecipe?> findRecipe, Func<string, string>? ownerOf = null, List<ContentDiagnostic>? skipped = null)
    {
        var population = PopulationBindings.Build(definitions);
        var bindings = new List<CityContentBinding>();
        var structures = new List<CityStructureDefinition>();
        var roads = new List<CityRoadDefinition>();
        var ground = new List<CityGroundDefinition>();

        foreach (var d in definitions.Where(IsCityContribution))
        {
            try { Read(d); }
            catch (Exception e) when (skipped != null && ContentDiagnostic.Recoverable(e)) { skipped.Add(new(packId, d.Id, "city", e.Message)); }
        }
        return new([.. bindings], [.. structures], [.. roads], [.. ground]);

        void Read(PreparedDefinition d)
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
            var binding = new CityContentBinding(reference, d.Type, d.Implementation, recipe.Handler, computer, player);
            population.TryGetValue(d.Id, out var pop);
            pop?.Validate();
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
                var structure = new CityStructureDefinition(reference, kind, name, sx, sy, min, max, price, pop, computer, variants,
                    stadium ? IntVal("capacity", 0) : 0);
                if (skipped != null) Validate(structure);
                bindings.Add(binding);
                structures.Add(structure);
            }
            else if (d.Type == "road")
            {
                CityRoadDefinition road;
                if (isTyped)
                {
                    road = new(reference, Str("style", "street"), Str("sidewalk", "shoulder"), IntVal("lanes", 2));
                }
                else
                {
                    var style = children.Single(n => n.GetProperty("tag").GetString() == "style").GetProperty("attributes");
                    road = new(reference, style.GetProperty("name").GetString()!, style.GetProperty("sidewalk").GetString()!,
                        int.Parse(style.GetProperty("lanes").GetString()!, CultureInfo.InvariantCulture));
                }
                if (skipped != null && (recipe.Handler != "road" || string.IsNullOrWhiteSpace(road.Style) ||
                    string.IsNullOrWhiteSpace(road.Sidewalk) || road.Lanes is < 1 or > 32))
                    throw new ArgumentException("Road style, sidewalk or lanes out of range.");
                bindings.Add(binding);
                roads.Add(road);
            }
            else if (d.Type == "land")
            {
                var (gx, gy) = Pair("grid");
                var land = new CityGroundDefinition(reference, recipe.Handler, price, gx, gy, pop, computer,
                    recipe.Handler == "random-land"
                        ? recipe.Data.GetProperty("fields").GetProperty("lands").EnumerateArray().Select(v =>
                            new DefinitionReference(ownerOf?.Invoke(v.GetString()!) ?? packId, v.GetString()!, v.GetString()!)).ToImmutableArray()
                        : []);
                if (skipped != null && (land.Price < 0 || land.GridX < 1 || land.GridY < 1))
                    throw new ArgumentException("Land price or grid out of range.");
                bindings.Add(binding);
                ground.Add(land);
            }
            else bindings.Add(binding);
        }
    }

    /// <summary>The per-structure constraints <see cref="CityProfile"/> enforces, checked one at a time.</summary>
    private static void Validate(CityStructureDefinition d)
    {
        if (string.IsNullOrWhiteSpace(d.Name) || d.SizeX is < 1 or > 32 || d.SizeY is < 1 or > 32 || d.MinimumHeight < 1 ||
            d.MaximumHeight < d.MinimumHeight || d.MaximumHeight > 256 || d.UnitPrice < 0 ||
            d.Kind != CityStructureKind.Variable && d.MinimumHeight != d.MaximumHeight || d.Kind == CityStructureKind.Stadium ||
            d.Kind == CityStructureKind.Half && (d.SizeX != 1 || d.SizeY != 1 || d.HalfVariants.IsDefaultOrEmpty ||
                d.HalfVariants.Any(v => v.Direction is < 0 or > 7 || v.Direction % 2 != 0 || v.Side is < 0 or > 1 || v.Color < 0)))
            throw new ArgumentException("City structure size, height, price or variants out of range.");
        d.Price(d.MaximumHeight);
        d.Footprint(d.MaximumHeight);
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
