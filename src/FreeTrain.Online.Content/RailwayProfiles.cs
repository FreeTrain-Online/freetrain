using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

// Exact mixed state/save/transport dispatch. Binds special rails, poles, signals,
// stationary accessories, and dummy cars by contribution type and implementation handler.
public static class RailwayProfiles
{
    // The four signal types share one recipe handler; the type decides the rule.
    private static readonly Dictionary<string, RailwayHandler> SignalHandlers = new(StringComparer.Ordinal)
    {
        ["railSignal"] = RailwayHandler.Signal,
        ["blockSystemSignal"] = RailwayHandler.BlockSystemSignal,
        ["passMonitorSignal"] = RailwayHandler.PassMonitorSignal,
        ["monitoringPoint"] = RailwayHandler.MonitoringPoint
    };
    private static readonly Lazy<RailwayProfile> bundled = new(() => Build(PreparedContentCatalog.Bundled, TerrainProfiles.Bundled));
    public static RailwayProfile Bundled => bundled.Value;
    /// <summary>The server's active composed profile (<see cref="ContentProfiles.Active"/>).</summary>
    public static RailwayProfile Active => ContentProfiles.Active;
    /// <summary>The active profile, for a world requiring it or a subset of its packs (W1: widened on load).</summary>
    public static RailwayProfile? Resolve(string ruleset, string contentVersion, IEnumerable<TerrainPack> packs) =>
        ruleset == RailwayProfile.Ruleset && contentVersion == RailwayProfile.ContentVersion &&
        Active.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, packs) ? Active : null;

    public static RailwayProfile Build(PreparedContentCatalog catalog, TerrainProfile terrain) =>
        Compose(catalog, [], terrain, catalog == PreparedContentCatalog.Bundled ? RollingStockCatalog.Bundled : RollingStockCatalog.Build(catalog));

    /// <summary>
    /// The system pack's bindings in their established order, then each optional pack's special rails,
    /// poles, signals, stationary accessories and dummy cars; then the station, city, fleet and stock
    /// parts from every pack. An optional binding that cannot run is reported in <paramref name="skipped"/>.
    /// </summary>
    internal static RailwayProfile Compose(PreparedContentCatalog catalog, IReadOnlyList<PreparedContentCatalog> optional,
        TerrainProfile terrain, RollingStockCatalog stock, List<ContentDiagnostic>? skipped = null)
    {
        if (new[] { catalog }.Concat(optional).Any(c => !terrain.Packs.Contains(new TerrainPack(c.PackId, c.Version))))
            throw new ArgumentException("Railway/terrain catalog mismatch.");
        var bindings = new List<RailwayBinding>();
        void Add(string id, RailwayHandler handler, int variant = -1, string recipeHandler = "source-geometry")
        {
            var recipe = catalog.FindRenderRecipe(catalog.PackId, id);
            if (recipe == null || recipe.Handler != recipeHandler || recipe.Data.GetProperty("status").GetString() != "ready" ||
                recipe.Data.GetProperty("frames").GetArrayLength() == 0 ||
                recipe.Data.GetProperty("frames").EnumerateArray().Any(f => f.GetProperty("status").GetString() is not ("ready" or "invisible")))
                throw new ArgumentException("Unavailable railway state recipe.");
            bindings.Add(new(new(catalog.PackId, id, id), handler, variant));
        }

        for (var i = 0; i < 60; i++) Add($"system:pattern/{i}",
            i < 12 ? RailwayHandler.Normal : i < 28 ? RailwayHandler.Junction : RailwayHandler.Slope, i);
        Add("system:pier", RailwayHandler.Pier, 0);
        Add("system:pier/slopeNE", RailwayHandler.Pier, 1);
        for (var d = 0; d < 8; d += 2)
            for (var i = 2; i < 4; i++)
            {
                var sprite = d + i - 2;
                var pattern = d / 2 * 4 + i;
                Add($"system:pattern/slope-support-{pattern}", RailwayHandler.SlopeSupport, sprite);
                Add($"system:pattern/underground-slope-support-{pattern}", RailwayHandler.SlopeWall, sprite);
            }

        // Bind special rails by type and implementation handler rather than hard-coded GUIDs.
        foreach (var sr in catalog.Definitions.Where(d => d.Type == "specialRail"))
        {
            var handler = sr.Implementation switch
            {
                "freetrain.world.rail.BridgeRailContributionImpl" => RailwayHandler.Bridge,
                "freetrain.world.rail.StealSupportedRailContributionImpl" => RailwayHandler.Girder,
                "freetrain.world.rail.TunnelRailContributionImpl" => RailwayHandler.Tunnel,
                "freetrain.world.rail.garage.TrainGarageContributionImpl" => RailwayHandler.Garage,
                _ => throw new ArgumentException($"Unsupported specialRail implementation: {sr.Implementation}")
            };
            Add(sr.Id, handler, recipeHandler: "special-rail");
            if (handler == RailwayHandler.Bridge)
            {
                for (var i = 0; i < 4; i++)
                    bindings.Add(new(new(catalog.PackId, $"system:bridge-pier/{i}", sr.Id), RailwayHandler.Pier, i + 2));
            }
        }

        foreach (var recipe in catalog.RenderRecipes.Where(r => r.Handler is "electric-pole" or "signal"))
        {
            var type = catalog.FindDefinition(catalog.PackId, recipe.Id)?.Type;
            Add(recipe.Id, recipe.Handler == "signal" && type != null && SignalHandlers.TryGetValue(type, out var signal) ? signal :
                recipe.Handler != "signal" && type == "electricPole" ? RailwayHandler.Pole :
                throw new ArgumentException("Railway contribution type mismatch."), recipeHandler: recipe.Handler);
        }

        // RRCrossing resolves the system crossing picture contribution.
        const string crossing = "{F4380415-A2F2-41d8-8FCD-ED25A470A84D}";
        if (catalog.FindDefinition(catalog.PackId, crossing) is not { Type: "picture", PluginId: "system" } ||
            catalog.FindRenderRecipe(catalog.PackId, crossing) is not { Handler: "metadata" })
            throw new ArgumentException("Unavailable crossing state binding.");
        bindings.Add(new(new(catalog.PackId, crossing, crossing), RailwayHandler.Crossing));

        foreach (var recipe in catalog.RenderRecipes.Where(r => r.Id.StartsWith("system:construction/", StringComparison.Ordinal)))
            Add(recipe.Id, RailwayHandler.ConstructionArt);

        foreach (var definition in catalog.Definitions.Where(d => d.Type == "railStationary"))
        {
            Add(definition.Id, RailwayHandler.Stationary, recipeHandler: "fixed-3d");
            var fields = catalog.FindRenderRecipe(catalog.PackId, definition.Id)!.Data.GetProperty("fields");
            var size = fields.GetProperty("size");
            bindings[^1] = bindings[^1] with
            {
                Stationary = new(size[0].GetInt32(), size[1].GetInt32(),
                    int.Parse(fields.GetProperty("height").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                    long.Parse(fields.GetProperty("price").GetString()!, System.Globalization.CultureInfo.InvariantCulture))
            };
        }

        foreach (var definition in catalog.Definitions.Where(d => d.Type == "DummyCar"))
        {
            Add(definition.Id, RailwayHandler.DummyCar, recipeHandler: "dummy-car");
            var colors = catalog.FindRenderRecipe(catalog.PackId, definition.Id)!.Data.GetProperty("fields").GetProperty("colors").GetInt32();
            bindings[^1] = bindings[^1] with { Colors = colors };
        }

        foreach (var definition in catalog.Definitions.Where(d => d.Type == "roadAccessory"))
            Add(definition.Id, RailwayHandler.RoadAccessory, recipeHandler: "road-accessory");

        foreach (var pack in optional)
            AddPackBindings(pack, bindings, skipped);
        var decorations = bindings.Where(b => TrafficLifecycle.IsRoadDecoration(b.Handler)).Select(b => b.Reference).ToHashSet();
        return new(terrain, bindings, stock.FleetProfile, StationProfiles.Compose(catalog, optional, terrain, skipped),
            CityProfiles.Compose(catalog, optional, terrain, skipped, decorations.Contains), StockMarketProfiles.Build(catalog.StockMarket));
    }

    private static void AddPackBindings(PreparedContentCatalog catalog, List<RailwayBinding> bindings, List<ContentDiagnostic>? skipped)
    {
        void Try(PreparedDefinition d, Func<RailwayBinding> bind)
        {
            try { bindings.Add(bind()); }
            catch (Exception e) when (skipped != null && ContentDiagnostic.Recoverable(e)) { skipped.Add(new(catalog.PackId, d.Id, "railway", e.Message)); }
        }
        RenderRecipe Ready(string id, string handler)
        {
            var recipe = catalog.FindRenderRecipe(catalog.PackId, id);
            if (recipe == null || recipe.Handler != handler || recipe.Data.GetProperty("status").GetString() != "ready" ||
                recipe.Data.GetProperty("frames").GetArrayLength() == 0 ||
                recipe.Data.GetProperty("frames").EnumerateArray().Any(f => f.GetProperty("status").GetString() is not ("ready" or "invisible")))
                throw new ArgumentException("Unavailable railway state recipe.");
            return recipe;
        }
        DefinitionReference Ref(string id) => new(catalog.PackId, id, id);
        foreach (var d in catalog.Definitions)
        {
            switch (d.Type)
            {
                case "specialRail":
                    Try(d, () =>
                    {
                        var handler = d.Implementation switch
                        {
                            "freetrain.world.rail.StealSupportedRailContributionImpl" => RailwayHandler.Girder,
                            "freetrain.world.rail.TunnelRailContributionImpl" => RailwayHandler.Tunnel,
                            "freetrain.world.rail.garage.TrainGarageContributionImpl" => RailwayHandler.Garage,
                            // A second bridge would need its own pier art bindings.
                            _ => throw new ArgumentException($"Unsupported optional specialRail implementation: {d.Implementation}")
                        };
                        Ready(d.Id, "special-rail");
                        return new(Ref(d.Id), handler);
                    });
                    break;
                case "electricPole":
                    Try(d, () => { Ready(d.Id, "electric-pole"); return new(Ref(d.Id), RailwayHandler.Pole); });
                    break;
                case var type when SignalHandlers.TryGetValue(type, out var signal):
                    Try(d, () => { Ready(d.Id, "signal"); return new(Ref(d.Id), signal); });
                    break;
                case "railStationary":
                    Try(d, () =>
                    {
                        var fields = Ready(d.Id, "fixed-3d").Data.GetProperty("fields");
                        var size = fields.GetProperty("size");
                        var type = new StationaryType(size[0].GetInt32(), size[1].GetInt32(),
                            int.Parse(fields.GetProperty("height").GetString()!, System.Globalization.CultureInfo.InvariantCulture),
                            long.Parse(fields.GetProperty("price").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
                        if (type.SizeX is < 1 or > 32 || type.SizeY is < 1 or > 32 || type.Height is < 1 or > 32 || type.Price < 0)
                            throw new ArgumentException("Stationary size, height or price out of range.");
                        return new(Ref(d.Id), RailwayHandler.Stationary, Stationary: type);
                    });
                    break;
                case "DummyCar":
                    Try(d, () =>
                    {
                        var colors = Ready(d.Id, "dummy-car").Data.GetProperty("fields").GetProperty("colors").GetInt32();
                        if (colors is < 1 or > 256) throw new ArgumentException("Dummy car colors out of range.");
                        return new(Ref(d.Id), RailwayHandler.DummyCar, Colors: colors);
                    });
                    break;
                case "roadAccessory":
                    Try(d, () => { Ready(d.Id, "road-accessory"); return new(Ref(d.Id), RailwayHandler.RoadAccessory); });
                    break;
            }
        }
    }
}
