using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FreeTrain.Online.Content.Loader;

/// <summary>
/// Outputs an optional (non-bundled) pack prepares beside its catalog so that a server can compose
/// its gameplay content and a browser can browse it without the full catalog:
/// <list type="bullet">
/// <item><c>profiles.json</c>: a profile fragment with only the sections the pack contributes, every
/// reference carrying the pack's own ID. The server composes fragments in pack order.</item>
/// <item><c>browse.json</c>: plugins, contribution summaries with categories, localizations, notices
/// and music, plus a content-addressed recipe shard per plugin.</item>
/// <item><c>recipes/*.json</c>: one plugin's recipes with the pictures, surface sets and masks they use.</item>
/// <item><c>rules.json</c>: typed records the server binds gameplay from, with recipe frames reduced
/// to their status and selector, so the full catalog is never kept in memory.</item>
/// </list>
/// </summary>
public static partial class PluginPackCompiler
{
    private static readonly JsonSerializerOptions OptionalJson = new(JsonSerializerDefaults.Web);

    public static string ShardName(string pluginId) => $"recipes/{Sha256Hex(Encoding.UTF8.GetBytes(pluginId))[..16]}.json";

    private static byte[] WithBrowse(byte[] preparedPack, PreparedMediaRef browse)
    {
        var node = JsonNode.Parse(preparedPack)!.AsObject();
        node["browseUrl"] = browse.Url;
        node["browseHash"] = browse.Sha256;
        return JsonSerializer.SerializeToUtf8Bytes(node, PrettyJson);
    }

    private static PreparedMediaRef WriteOptionalOutputs(
        PluginSetManifest set, string contentKey, List<ParsedPluginManifest> ordered,
        List<TypedContribution> contributions, object[] contributionsJson, List<CompiledRecipe> recipes, object[] recipesJson,
        Dictionary<string, object> pictureJsonById,
        Dictionary<string, Dictionary<string, object>> surfaceSets, Dictionary<string, string[]> masks,
        Dictionary<string, object> localizations, List<PluginNotice> notices, List<object> musicTracks,
        Dictionary<string, Dictionary<string, object>> assets,
        Func<string, byte[], string?, PreparedMediaRef> writeFile)
    {
        var generated = contributions.Select(c => c is CommercialContributionRecord { Generated: not null } or VarHeightBuildingContributionRecord { Generated: not null }).ToArray();
        // Recipe shards: one per plugin, in plugin order.
        var shards = new List<object>();
        var recipeIndex = recipes.Select((r, i) => (r, i)).ToLookup(x => x.r.PluginId, StringComparer.Ordinal);
        foreach (var plugin in ordered)
        {
            var mine = recipeIndex[plugin.Id].ToList();
            if (mine.Count == 0) continue;
            var setIds = new SortedSet<string>(StringComparer.Ordinal);
            var maskIds = new SortedSet<string>(StringComparer.Ordinal);
            var pictureIds = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var (recipe, _) in mine)
                foreach (var frame in recipe.Frames)
                {
                    if (frame.SurfaceSet != null) setIds.Add(frame.SurfaceSet);
                    if (frame.BaseSurfaceSet != null) setIds.Add(frame.BaseSurfaceSet);
                    if (frame.Masks != null) foreach (var m in frame.Masks.Values) maskIds.Add(m);
                    if (frame.PictureId != null) pictureIds.Add(frame.PictureId);
                }
            var shard = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["schemaVersion"] = 1,
                ["packId"] = set.Id,
                ["version"] = set.Version,
                ["pluginId"] = plugin.Id,
                ["renderRecipes"] = mine.Select(x => recipesJson[x.i]).ToArray(),
                // Reference-pack pictures are registered by their own pack and absent here.
                ["pictures"] = pictureIds.Where(pictureJsonById.ContainsKey).Select(id => pictureJsonById[id]).ToArray(),
                ["surfaceSets"] = setIds.ToDictionary(id => id, id => (object)surfaceSets[id], StringComparer.Ordinal),
                ["masks"] = maskIds.ToDictionary(id => id, id => masks[id], StringComparer.Ordinal),
            };
            var media = writeFile(ShardName(plugin.Id), JsonSerializer.SerializeToUtf8Bytes(shard, OptionalJson), "application/json");
            shards.Add(new { pluginId = plugin.Id, url = media.Url, sha256 = media.Sha256, bytes = media.Bytes });
        }

        // Fixed maps (FixedHeightmaps.Read). The image is kept byte for byte: the server decodes it when a
        // world is created, and a heightmap has neither a color key nor a night variant.
        var fixedHeightmaps = contributions.OfType<FixedHeightmapContributionRecord>().Select(m =>
        {
            var plugin = ordered.Single(p => p.Id == m.PluginId);
            var bytes = File.ReadAllBytes(PluginXmlParser.ResolveSafeFile(plugin.DirectoryPath, m.ImageHref, m.SourcePath));
            return new
            {
                id = m.Id, name = m.Name ?? "", author = m.Author ?? "", description = m.Description ?? "",
                dimensions = new { h = m.SizeX, v = m.SizeY, z = m.Height }, waterLevel = m.WaterLevel,
                image = writeFile($"media/heightmaps/{Sha256Hex(bytes)}.bin", bytes, "application/octet-stream")
            };
        }).ToArray();

        var browse = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["schemaVersion"] = 1,
            ["packId"] = set.Id,
            ["version"] = set.Version,
            ["contentKey"] = contentKey,
            ["source"] = new { revision = PreparedContentCatalog.SourceRevision, subtree = "trunk", engineVersion = "2.1.1.12" },
            ["pluginOrder"] = ordered.Select(p => p.Id).ToArray(),
            ["plugins"] = ordered.Select(p => new
            {
                id = p.Id, path = p.SourcePath, scope = "in-scope", title = p.Title, author = p.Author,
                homepage = p.Homepage, version = p.Version, dependencies = p.Dependencies.ToArray()
            }).ToArray(),
            ["excluded"] = set.Exclusions.Select(e => new { pluginId = e.PluginId, reason = e.Reason }).ToArray(),
            // Children carry no text of their own; a browser resolves one through generatedFrom's parent.
            ["contributions"] = contributionsJson.Where((_, i) => !generated[i]).ToArray(),
            ["localizations"] = localizations,
            ["notices"] = notices.Select(n => new { path = n.Path, url = n.Url, sha256 = n.Sha256 }).ToArray(),
            ["musicTracks"] = musicTracks,
            ["fixedHeightmaps"] = fixedHeightmaps,
            // Departure bell (MelodySet) and BGM recordings: a browser binds and plays them from here.
            ["assets"] = assets.Values.Where(a => (string)a["mediaType"] is "wav" or "opus").ToArray(),
            ["shards"] = shards,
        };
        var browseMedia = writeFile("browse.json", JsonSerializer.SerializeToUtf8Bytes(browse, OptionalJson), "application/json");

        var rules = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["schemaVersion"] = 1,
            ["packId"] = set.Id,
            ["version"] = set.Version,
            ["contentKey"] = contentKey,
            ["pluginOrder"] = ordered.Select(p => p.Id).ToArray(),
            ["plugins"] = ordered.Select(p => new { id = p.Id, scope = "in-scope", dependencies = p.Dependencies.ToArray() }).ToArray(),
            ["contributions"] = contributionsJson,
            ["pictures"] = pictureJsonById.Keys.Order(StringComparer.Ordinal).Select(id => new { id, status = "prepared-picture" }).ToArray(),
            ["renderRecipes"] = recipes.Select(r => new
            {
                id = r.Id, pluginId = r.PluginId, sourcePath = r.SourcePath, handler = r.Handler, status = r.Status, fields = r.Fields,
                frames = r.Frames.Select(f => new { key = f.Key, cell = f.Cell, status = f.Status, pictureId = f.PictureId, selector = f.Selector }).ToArray()
            }).ToArray(),
            ["assets"] = assets.Values.Where(a => (string)a["mediaType"] == "wav").ToArray(),
        };
        writeFile("rules.json", JsonSerializer.SerializeToUtf8Bytes(rules, OptionalJson), "application/json");
        return browseMedia;
    }

    /// <summary>
    /// The optional-pack counterpart of the bundled profile bundle: only contributed sections, with the
    /// same row shapes. A GenericStructure parent becomes a <c>genericStructures</c> selector row and its
    /// children are ordinary city structures marked with <c>generatedFrom</c>.
    /// </summary>
    private static byte[] BuildOptionalProfilesJson(
        PluginSetManifest set, List<ParsedPluginManifest> ordered, List<TypedContribution> contribs, List<CompiledRecipe> recipes,
        IReadOnlyDictionary<(string PluginId, string Src), string> tileUrls)
    {
        var packId = set.Id;
        var requiredPacks = new[] { new { id = packId, version = set.Version } };
        object Def(string id, string? recipeId = null) => new { packId, contributionId = id, recipeId = recipeId ?? id };
        object StockBind(string id) => new { packId, version = set.Version, contributionId = id };
        var recipeById = recipes.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var pluginById = ordered.ToDictionary(p => p.Id, StringComparer.Ordinal);
        string LocalizedJa(string pluginId, string contribId, string field, string? fallback) =>
            pluginById.TryGetValue(pluginId, out var pl) && pl.Localizations?.Locales.TryGetValue("ja", out var ja) == true &&
            ja.TryGetValue($"{contribId}/{field}", out var entry) ? entry.Text : fallback ?? "";

        var terrainDefs = recipes.Where(r => r.Handler is "forest" or "terrace" or "creek").Select(r => (object)new
        {
            reference = Def(r.Id),
            kind = r.Handler == "forest" ? "mountain" : r.Handler,
            treeSpriteCount = r.Handler == "forest" ? int.Parse(r.Fields["count"].ToString()!, CultureInfo.InvariantCulture) : 0,
            treeDensity = r.Handler == "forest" ? int.Parse(r.Fields["density"].ToString()!, CultureInfo.InvariantCulture) : 0,
            price = r.Handler == "forest" ? long.Parse(r.Fields["price"].ToString()!, CultureInfo.InvariantCulture) : 0L
        }).ToArray();

        var railBindings = new List<object>();
        void AddRail(string id, string handler, int variant = -1) => railBindings.Add(new { reference = Def(id), handler, variant });
        foreach (var sr in contribs.OfType<SpecialRailContributionRecord>())
        {
            var kind = sr.Implementation.Split('.')[^1] switch
            {
                "BridgeRailContributionImpl" => "bridge",
                "StealSupportedRailContributionImpl" => "girder",
                "TunnelRailContributionImpl" => "tunnel",
                "TrainGarageContributionImpl" => "garage",
                _ => null
            };
            if (kind != null) AddRail(sr.Id, kind);
        }
        foreach (var r in recipes.Where(r => r.Handler is "electric-pole" or "signal"))
            AddRail(r.Id, r.Handler == "signal" ? "signal" : "pole");
        var groupCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var stationaryTypes = new List<object>();
        foreach (var st in contribs.OfType<RailStationaryContributionRecord>())
        {
            var groupEn = st.Group ?? "";
            var groupJa = LocalizedJa(st.PluginId, st.Id, "group", groupEn);
            var variant = groupCounts[groupEn] = groupCounts.GetValueOrDefault(groupEn) + 1;
            railBindings.Add(new { reference = Def(st.Id), handler = "stationary", variant = -1,
                stationary = new { sizeX = st.SizeX, sizeY = st.SizeY, height = st.Height, price = st.Price } });
            stationaryTypes.Add(new { id = st.Id, pluginId = st.PluginId, groupJa, groupEn, variant, sizeX = st.SizeX, sizeY = st.SizeY, height = st.Height, price = st.Price });
        }
        var roadCars = new List<object>();
        foreach (var dc in contribs.OfType<DummyCarContributionRecord>())
        {
            var r = recipeById[dc.Id];
            var colors = Convert.ToInt32(r.Fields["colors"], CultureInfo.InvariantCulture);
            var swatches = new int[]?[colors];
            for (var c = 0; c < colors; c++)
            {
                var frame = r.Frames.First(f => Convert.ToInt32(f.Selector["color"], CultureInfo.InvariantCulture) == c);
                if (frame.Effect.Kind == "simple") swatches[c] = [255, 0, 0];
                else if (frame.Effect.Kind == "color-map" && frame.Effect.Maps != null)
                {
                    var m = frame.Effect.Maps.FirstOrDefault(x => x.Sr == 255 && x.Sg == 0 && x.Sb == 0);
                    swatches[c] = m != null ? [m.Tr, m.Tg, m.Tb] : null;
                }
            }
            railBindings.Add(new { reference = Def(dc.Id), handler = "dummycar", variant = -1, colors });
            roadCars.Add(new { reference = Def(dc.Id), pluginId = dc.PluginId, original = dc.PluginId.StartsWith("online.freetrain.", StringComparison.Ordinal), name = dc.Name, colors, swatches });
        }

        // Road accessories (RoadAccessoryContribution): a name and two orientations, no colours or price.
        var roadAccessories = new List<object>();
        foreach (var ra in contribs.Where(c => c.Type == "roadAccessory"))
        {
            railBindings.Add(new { reference = Def(ra.Id), handler = "roadaccessory", variant = -1 });
            roadAccessories.Add(new { reference = Def(ra.Id), pluginId = ra.PluginId, name = ra.Name ?? "" });
        }

        var carsById = contribs.OfType<TrainCarContributionRecord>().ToDictionary(c => c.Id, StringComparer.Ordinal);
        (int Normal, int Seated) CarCap(string cid)
        {
            var cur = carsById[cid];
            var guard = 0;
            while (cur.BaseCarRef != null && carsById.TryGetValue(cur.BaseCarRef, out var next) && guard++ < 64) cur = next;
            return (cur.Capacity, cur.SeatedCapacity);
        }
        var fleetTrains = new List<object>();
        var stockCatalog = new List<object>();
        foreach (var tr in contribs.OfType<TrainContributionRecord>())
        {
            var patterns = tr.Patterns != null ? tr.Patterns.Values.Select(v => v.ToArray()).ToArray() : [];
            var bind = StockBind(tr.Id);
            fleetTrains.Add(new { binding = bind, pricePerCar = tr.Price, head = tr.HeadCarRef, body = tr.BodyCarRef, tail = tr.TailCarRef, patterns });
            var sp = tr.Speed.ToLowerInvariant();
            var minutes = sp switch { "slow" => 4, "medium" => 3, "fast" => 2, "superb" => 1, _ => int.TryParse(sp, CultureInfo.InvariantCulture, out var n) ? n : 0 };
            var lengths = Enumerable.Range(1, 100).Where(n => (tr.BodyCarRef != null || patterns.Any(p => p.Length == n)) && (long)tr.Price * n <= int.MaxValue).ToArray();
            stockCatalog.Add(new
            {
                id = tr.Id, pluginId = tr.PluginId, binding = bind,
                company = tr.Company, type = tr.TrainType, name = tr.Name, author = tr.Author, description = tr.Description,
                companyJa = LocalizedJa(tr.PluginId, tr.Id, "company", tr.Company),
                typeJa = LocalizedJa(tr.PluginId, tr.Id, "type", tr.TrainType),
                nameJa = LocalizedJa(tr.PluginId, tr.Id, "name", tr.Name),
                authorJa = LocalizedJa(tr.PluginId, tr.Id, "author", tr.Author),
                descriptionJa = LocalizedJa(tr.PluginId, tr.Id, "description", tr.Description),
                minutes, fare = tr.Fare, amenity = Math.Clamp(tr.Amenity, 50, 200), lengths
            });
        }
        var fleetProfile = new
        {
            colorTemplates = contribs.OfType<ColorMapTrainPictureContributionRecord>().Select(c => Def(c.Id)).ToArray(),
            requiredPacks,
            cars = contribs.OfType<TrainCarContributionRecord>().Select(c =>
            {
                var (n, s) = CarCap(c.Id);
                return new { reference = Def(c.Id), normal = n, seated = s };
            }).ToArray(),
            trains = fleetTrains,
            providers = Array.Empty<object>()
        };

        var stationProfile = new
        {
            definitions = contribs.OfType<StationContributionRecord>().Select(s => new { reference = Def(s.Id), sizeX = s.SizeX, sizeY = s.SizeY, height = s.Height }).ToArray(),
            bells = contribs.OfType<TrainDepartureBellContributionRecord>().Select(b => Def(b.Id)).ToArray()
        };

        var cityStructures = new List<object>();
        var genericStructures = new List<object>();
        foreach (var c in contribs)
        {
            // GenericStructure children are not listed: a reader expands them from the selector row
            // (ExpandGenericStructures in web/src/lib/content-profiles.ts), which keeps this fragment small.
            if (c is CommercialContributionRecord { Generated: null } com)
                cityStructures.Add(new { reference = Def(com.Id), kind = "fixed", sizeX = com.SizeX, sizeY = com.SizeY, minimumHeight = com.Height, maximumHeight = com.Height, unitPrice = com.Price.ToString(CultureInfo.InvariantCulture), population = ProfilePopulation(com.Population), computerCannotBuild = com.ComputerCannotBuild, halfVariants = Array.Empty<object>() });
            else if (c is VarHeightBuildingContributionRecord { Generated: null } vh)
                cityStructures.Add(new { reference = Def(vh.Id), kind = "variable", sizeX = vh.SizeX, sizeY = vh.SizeY, minimumHeight = vh.MinHeight, maximumHeight = vh.MaxHeight, unitPrice = vh.Price.ToString(CultureInfo.InvariantCulture), population = ProfilePopulation(vh.Population), computerCannotBuild = vh.ComputerCannotBuild, halfVariants = Array.Empty<object>() });
            else if (c is HalfVoxelContributionRecord hv)
                cityStructures.Add(new
                {
                    reference = Def(hv.Id), kind = "half", sizeX = 1, sizeY = 1, minimumHeight = hv.Height, maximumHeight = hv.Height,
                    unitPrice = hv.Price.ToString(CultureInfo.InvariantCulture), population = ProfilePopulation(hv.Population), computerCannotBuild = hv.ComputerCannotBuild,
                    halfVariants = recipeById[hv.Id].Frames.Select(f => new
                    {
                        direction = Convert.ToInt32(f.Selector["direction"], CultureInfo.InvariantCulture),
                        side = 1 - Convert.ToInt32(f.Selector["side"], CultureInfo.InvariantCulture),
                        color = Convert.ToInt32(f.Selector["color"], CultureInfo.InvariantCulture)
                    }).ToArray()
                });
            else if (c is GenericStructureContributionRecord gs)
                genericStructures.Add(GenericStructureProfile(gs, Def(gs.Id)));
        }
        var cityGround = contribs.OfType<LandContributionRecord>().Select(l =>
        {
            var r = recipeById[l.Id];
            var sels = r.Handler == "random-land" ? ((string[])r.Fields["lands"]).Select(id => Def(id)).ToArray() : [];
            return new
            {
                reference = Def(l.Id), handler = r.Handler, selections = sels, price = l.Price.ToString(CultureInfo.InvariantCulture),
                gridX = l.GridX, gridY = l.GridY, population = ProfilePopulation(l.Population), computerCannotBuild = l.ComputerCannotBuild,
                remover = l.Implementation.EndsWith("FenceRemover", StringComparison.Ordinal)
            };
        }).ToArray();
        var cityProfile = new
        {
            requiredPacks,
            structures = cityStructures,
            ground = cityGround,
            roads = contribs.OfType<RoadContributionRecord>().Select(r => Def(r.Id)).ToArray(),
            roadExtensions = new[] { "roadAccessory", "DummyCar" }.Select(type => new
            {
                sourceType = type,
                definitions = contribs.Where(c => c.Type == type).Select(c => Def(c.Id)).ToArray()
            }).ToArray()
        };

        var bundle = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["schemaVersion"] = 1,
            ["packId"] = packId,
            ["version"] = set.Version,
            ["requiredPacks"] = requiredPacks,
            ["terrainProfile"] = new { requiredPacks, definitions = terrainDefs },
            ["railwayProfile"] = new { requiredPacks, bindings = railBindings },
            ["stationaryTypes"] = stationaryTypes,
            ["roadCars"] = roadCars,
            ["roadAccessories"] = roadAccessories,
            ["fleetProfile"] = fleetProfile,
            ["stockCatalog"] = stockCatalog,
            ["stationProfile"] = stationProfile,
            ["cityProfile"] = cityProfile,
            ["genericStructures"] = genericStructures,
            ["colorSchemes"] = ColorSchemeRows(contribs, LocalizedJa, tileUrls),
            ["pluginManifests"] = new
            {
                packId, version = set.Version, sourceRevision = set.Version, engineVersion = "2.1.1.12",
                plugins = ordered.Select(p => new { id = p.Id, homepage = p.Homepage, version = p.Version }).ToArray(),
                excluded = set.Exclusions.Select(e => new { id = e.PluginId, title = e.PluginId, author = "", reason = e.Reason }).ToArray()
            },
        };
        return JsonSerializer.SerializeToUtf8Bytes(bundle, CompactJson);
    }

    private static object GenericStructureProfile(GenericStructureContributionRecord gs, object reference) => new
    {
        reference, pluginId = gs.PluginId, name = gs.Name, design = gs.Design,
        kind = gs.Variable ? "variable" : "fixed", colors = gs.Colors, sprites = gs.Sprites,
        directions = gs.Directions.ToArray(), opposite = gs.Opposite.ToArray(),
        sizeX = gs.SizeX, sizeY = gs.SizeY, minimumHeight = gs.MinHeight, maximumHeight = gs.MaxHeight,
        unitPrice = gs.Price.ToString(CultureInfo.InvariantCulture), population = ProfilePopulation(gs.Population),
        computerCannotBuild = gs.ComputerCannotBuild, playerCannotBuild = gs.PlayerCannotBuild
    };

    /// <summary>Serializes a population expression with the exact browser profile row shape.</summary>
    private static object? ProfilePopulation(FreeTrain.Online.Simulation.Population? p)
    {
        if (p == null) return null;
        if (p.Kind == "StadiumPopulation") return new { kind = "StadiumPopulation", @base = 10, factor = 1, entering = 10, children = Array.Empty<object>(), tables = Array.Empty<object>() };
        return new
        {
            kind = p.Kind,
            @base = p.Kind == "CombinationPopulation" ? 0 : p.Base,
            factor = p.Factor,
            entering = p.Entering,
            children = p.Children.IsDefaultOrEmpty ? Array.Empty<object>() : p.Children.Select(ProfilePopulation).ToArray(),
            tables = p.Tables.IsDefaultOrEmpty ? Array.Empty<object>() : p.Tables.Select(row => row.ToArray()).ToArray()
        };
    }
}
