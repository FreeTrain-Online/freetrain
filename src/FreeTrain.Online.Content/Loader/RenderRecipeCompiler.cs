using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace FreeTrain.Online.Content.Loader;

public sealed record CompiledPictureVariant(string Season, string DayPath, string DayTreatment, string NightPath, string NightTreatment);
public sealed record CompiledPicture(string Id, string PluginId, ImmutableArray<CompiledPictureVariant> Variants);

public sealed class CompiledFrame
{
    public required string Key { get; init; }
    public string? PictureId { get; init; }
    public int[]? Rectangle { get; init; }
    public int[]? Anchor { get; init; }
    public required int[] Cell { get; init; }
    public int Stage { get; init; } = 20;
    public SpriteEffect Effect { get; init; } = SpriteEffect.Simple;
    public Dictionary<string, object> Selector { get; init; } = new(StringComparer.Ordinal);
    public required string Status { get; set; } // "ready", "invisible", "invalid-source-crop"
    public List<string>? InvalidVariants { get; init; }
    public string? SurfaceSet { get; set; }
    public string? BaseSurfaceSet { get; set; }
    public Dictionary<string, string>? Masks { get; set; }
}

public sealed class CompiledRecipe
{
    public required string Id { get; init; }
    public required string PluginId { get; init; }
    public required string SourcePath { get; init; }
    public required string Handler { get; init; }
    public string? SourceSymbol { get; init; }
    public Dictionary<string, object> Fields { get; init; } = new(StringComparer.Ordinal);
    public List<CompiledFrame> Frames { get; init; } = [];
    public string Status => Frames.Any(f => f.Status == "invalid-source-crop") ? "source-diagnostic" : "ready";
    public Dictionary<string, object>? SourceCorrection { get; init; }
}

/// <summary>
/// Trusted portable sprite compiler for plugin and core system recipes.
/// Out-of-bounds source crops emit warnings and mark affected frames invalid-source-crop rather than clipping.
/// </summary>
public sealed class RenderRecipeCompiler
{
    private const string StadiumStructureImpl = "freetrain.world.soccerstadium.StructureContributionImpl";
    private readonly Dictionary<string, CompiledPicture> pictures;
    private readonly Dictionary<string, (int Width, int Height)> assetDims;
    private readonly Dictionary<string, TypedContribution> definitions;
    private readonly List<PluginLoadIssue> warnings;

    public RenderRecipeCompiler(
        Dictionary<string, CompiledPicture> pictures,
        Dictionary<string, (int Width, int Height)> assetDims,
        Dictionary<string, TypedContribution> definitions,
        List<PluginLoadIssue> warnings)
    {
        this.pictures = pictures;
        this.assetDims = assetDims;
        this.definitions = definitions;
        this.warnings = warnings;
    }

    public List<CompiledRecipe> CompileAll(IReadOnlyList<TypedContribution> contributions, IReadOnlyDictionary<string, CompiledRecipe>? externalRecipes = null)
    {
        var recipes = new List<CompiledRecipe>(contributions.Count);
        foreach (var d in contributions)
            recipes.Add(CompileOne(d));

        var byId = new Dictionary<string, CompiledRecipe>(StringComparer.Ordinal);
        if (externalRecipes != null)
            foreach (var (k, v) in externalRecipes) byId[k] = v;
        foreach (var r in recipes) byId[r.Id] = r;

        foreach (var r in recipes)
        {
            if (r.Handler != "reverse-train-car") continue;
            var baseId = (string)r.Fields["base"];
            if (!byId.TryGetValue(baseId, out var baseRecipe) || baseRecipe.Handler != "train-car")
                throw new InvalidDataException($"Invalid reversed train car base '{baseId}' on '{r.Id}'.");
            foreach (var (k, v) in baseRecipe.Fields)
                if (k != "base") r.Fields[k] = v;
            var asym = baseRecipe.Fields.TryGetValue("asymmetric", out var a) && a is true;
            foreach (var f in baseRecipe.Frames)
            {
                var sel = new Dictionary<string, object>(f.Selector, StringComparer.Ordinal);
                if (asym)
                {
                    if (sel.TryGetValue("angle", out var ang)) sel["angle"] = Convert.ToInt32(ang) ^ 8;
                    if (sel.TryGetValue("slope", out var slp)) sel["slope"] = Convert.ToInt32(slp) ^ 5;
                }
                r.Frames.Add(new CompiledFrame
                {
                    Key = f.Key,
                    PictureId = f.PictureId,
                    Rectangle = f.Rectangle?.ToArray(),
                    Anchor = f.Anchor?.ToArray(),
                    Cell = f.Cell.ToArray(),
                    Stage = f.Stage,
                    Effect = f.Effect,
                    Selector = sel,
                    Status = f.Status,
                    InvalidVariants = f.InvalidVariants?.ToList()
                });
            }
        }
        return recipes;
    }

    private CompiledRecipe CompileOne(TypedContribution d)
    {
        var frames = new List<CompiledFrame>();
        var fields = new Dictionary<string, object>(StringComparer.Ordinal);
        var handler = "metadata";

        switch (d)
        {
            case CommercialContributionRecord c:
                handler = "fixed-3d";
                fields["size"] = new[] { c.SizeX, c.SizeY };
                fields["height"] = c.Height.ToString(CultureInfo.InvariantCulture);
                fields["price"] = c.Price.ToString(CultureInfo.InvariantCulture);
                LoadDefaultSprites(frames, "voxel", c.SpriteXml, c.Id, c.SourcePath, [c.SizeX, c.SizeY, c.Height], "3d",
                    c.Generated?.ParentId);
                break;

            case StationContributionRecord st:
                handler = "fixed-3d";
                fields["size"] = new[] { st.SizeX, st.SizeY };
                fields["height"] = st.Height.ToString(CultureInfo.InvariantCulture);
                fields["price"] = st.Price.ToString(CultureInfo.InvariantCulture);
                if (st.OperationCost != 0) fields["operationCost"] = st.OperationCost.ToString(CultureInfo.InvariantCulture);
                LoadDefaultSprites(frames, "voxel", st.SpriteXml, st.Id, st.SourcePath, [st.SizeX, st.SizeY, st.Height], "3d");
                break;

            case RailStationaryContributionRecord rs:
                handler = "fixed-3d";
                fields["size"] = new[] { rs.SizeX, rs.SizeY };
                fields["height"] = rs.Height.ToString(CultureInfo.InvariantCulture);
                fields["price"] = rs.Price.ToString(CultureInfo.InvariantCulture);
                LoadDefaultSprites(frames, "voxel", rs.SpriteXml, rs.Id, rs.SourcePath, [rs.SizeX, rs.SizeY, rs.Height], "3d");
                break;

            case CoreMetaContributionRecord cm when cm.Implementation == StadiumStructureImpl:
                handler = "fixed-3d";
                fields["size"] = new[] { cm.SizeX, cm.SizeY };
                fields["height"] = cm.Height.ToString(CultureInfo.InvariantCulture);
                fields["price"] = cm.Price.ToString(CultureInfo.InvariantCulture);
                if (cm.Capacity > 0) fields["capacity"] = cm.Capacity.ToString(CultureInfo.InvariantCulture);
                LoadDefaultSprites(frames, "voxel", cm.RawXml.Element("sprite")!, cm.Id, cm.SourcePath, [cm.SizeX, cm.SizeY, cm.Height], "3d");
                break;

            case VarHeightBuildingContributionRecord vh:
                handler = "variable-height";
                var tops = vh.PicturesXml.Elements("top").ToList();
                var bottoms = vh.PicturesXml.Elements("bottom").ToList();
                var middle = vh.PicturesXml.Element("middle") ?? throw new InvalidDataException($"{vh.Id}: missing <middle>.");
                fields["size"] = new[] { vh.SizeX, vh.SizeY };
                fields["price"] = vh.Price.ToString(CultureInfo.InvariantCulture);
                fields["minHeight"] = vh.MinHeight.ToString(CultureInfo.InvariantCulture);
                fields["maxHeight"] = vh.MaxHeight.ToString(CultureInfo.InvariantCulture);
                fields["topCount"] = tops.Count;
                fields["bottomCount"] = bottoms.Count;
                // Only the generic (AbstractExStructure) constructor reads middle/@overlay, and it loads
                // the middle with size.x*8 like top/bottom; the direct constructor uses 16.
                fields["overlay"] = vh.Generated?.Overlay ?? false;
                var owner = vh.Generated?.ParentId;
                for (var i = 0; i < tops.Count; i++)
                    LoadDefaultSprites(frames, $"top/{i}", tops[i], vh.Id, vh.SourcePath, [vh.SizeX, vh.SizeY, vh.SizeX * 8], "2d", owner);
                for (var i = 0; i < bottoms.Count; i++)
                    LoadDefaultSprites(frames, $"bottom/{i}", bottoms[i], vh.Id, vh.SourcePath, [vh.SizeX, vh.SizeY, vh.SizeX * 8], "2d", owner);
                LoadDefaultSprites(frames, "middle", middle, vh.Id, vh.SourcePath,
                    [vh.SizeX, vh.SizeY, vh.Generated != null ? vh.SizeX * 8 : 16], "2d", owner);
                break;

            case HalfVoxelContributionRecord hv:
            {
                handler = "half-voxel";
                fields["height"] = hv.Height.ToString(CultureInfo.InvariantCulture);
                fields["price"] = hv.Price.ToString(CultureInfo.InvariantCulture);
                var picId = ResolvePictureId(hv.SpriteXml, hv.Id);
                (int Dx, int Dy)[] offsets = [(0, -8), (-8, -8), (0, -8), (-8, -8), (-8, -4), (0, -4), (-8, -4), (0, -4)];
                var mapEl = hv.SpriteXml.Element("map");
                var colors = new List<(byte R, byte G, byte B)?>();
                int hueChannel = -1;
                if (mapEl != null)
                {
                    var libId = mapEl.Attribute("to")?.Value.Trim() ?? "";
                    if (!definitions.TryGetValue(libId, out var libDef) || libDef is not ColorLibraryContributionRecord lib)
                        throw new InvalidDataException($"{hv.Id}: unknown ColorLibrary '{libId}'.");
                    foreach (var col in lib.Colors) colors.Add(col);
                    var fromParts = (mapEl.Attribute("from")?.Value ?? "").Split(',');
                    hueChannel = Array.IndexOf(fromParts, "*");
                }
                else
                {
                    colors.Add(null);
                }

                var patterns = hv.SpriteXml.Elements("pattern").ToList();
                for (var pi = 0; pi < patterns.Count; pi++)
                {
                    var pat = patterns[pi];
                    var dir = (pat.Attribute("direction")?.Value.Trim()) switch
                    {
                        "north" => 0, "east" => 2, "south" => 4, "west" => 6,
                        var other => throw new InvalidDataException($"{hv.Id}: invalid half-voxel direction '{other}'.")
                    };
                    var sideAttr = pat.Attribute("side")?.Value.Trim();
                    // ExAV parseSide means a missing side as "either", but reads the absent attribute's Value
                    // before its null check and throws. Adapted: the intended default applies.
                    // ExAV silently draws nothing for an unknown side; reject it here so that a typo is reported.
                    int[] sides = sideAttr switch
                    {
                        null or "either" => [0, 1], "fore" => [0], "back" => [1],
                        _ => throw new InvalidDataException($"{hv.Id}: half-voxel side must be 'fore', 'back' or 'either' (got '{sideAttr}').")
                    };
                    var (ox, oy) = ParsePair(pat.Attribute("origin")?.Value ?? "");
                    foreach (var si in sides)
                    {
                        var off = offsets[dir / 2 + si * 4];
                        for (var ci = 0; ci < colors.Count; ci++)
                        {
                            var fx = SpriteEffect.Simple;
                            if (colors[ci] is { } col && hueChannel is >= 0 and < 3)
                            {
                                var targets = new (byte, byte, byte)?[3];
                                targets[hueChannel] = col;
                                fx = new SpriteEffect("hue", HueTargets: targets);
                            }
                            AddFrame(frames, $"pattern/{pi}/{si}/{ci}", picId, [ox, oy, 24, 8 + hv.Height * 16],
                                [off.Dx, off.Dy + hv.Height * 16], [0, 0, 0], 20, fx, hv.Id, hv.SourcePath,
                                new() { ["direction"] = dir, ["side"] = si, ["color"] = ci });
                        }
                    }
                }
                break;
            }

            case TrainCarContributionRecord tc:
            {
                var shortName = tc.Implementation.Split('.')[^1];
                if (shortName == "ReverseTrainCarImpl")
                {
                    handler = "reverse-train-car";
                    fields["base"] = tc.BaseCarRef ?? throw new InvalidDataException($"{tc.Id}: ReverseTrainCarImpl missing base/@carRef.");
                }
                else
                {
                    handler = "train-car";
                    var asym = shortName == "AsymTrainCarImpl";
                    fields["capacity"] = tc.Capacity.ToString(CultureInfo.InvariantCulture);
                    fields["seatedcapacity"] = tc.SeatedCapacity.ToString(CultureInfo.InvariantCulture);
                    fields["asymmetric"] = asym;
                    string picId;
                    int ox, oy;
                    SpriteEffect fx;
                    if (shortName is "ColorTestTrainCar" or "ColoredTrainCarImpl")
                    {
                        var mapping = shortName == "ColoredTrainCarImpl" ? tc.RawXml.Element("colorMap") : null;
                        picId = mapping?.Attribute("picture")?.Value.Trim()
                            ?? definitions.Values.OfType<ColorMapTrainPictureContributionRecord>().First().Id;
                        ox = 0; oy = 0;
                        (byte R, byte G, byte B)[] srcCols = [(0, 0, 255), (0, 0, 180), (0, 255, 0), (0, 180, 0), (255, 0, 0), (180, 0, 0), (255, 255, 0), (180, 180, 0)];
                        (byte R, byte G, byte B)[] dstBase = mapping != null
                            ? [ParseColor(mapping.Attribute("base")!.Value), ParseColor(mapping.Attribute("line1")!.Value),
                               ParseColor(mapping.Attribute("line2")!.Value), ParseColor(mapping.Attribute("line3")!.Value)]
                            : [(255, 0, 0), (0, 0, 255), (0, 255, 0), (255, 255, 0)];
                        if (mapping != null)
                        {
                            fields["colorTemplate"] = picId;
                            fields["colors"] = dstBase.Select(c => new[] { (int)c.R, c.G, c.B }).ToArray();
                        }
                        var maps = new List<ColorMapEntry>(8);
                        for (var k = 0; k < 4; k++)
                        {
                            var c = dstBase[k];
                            var dark = ((byte)(c.R * 180 / 255), (byte)(c.G * 180 / 255), (byte)(c.B * 180 / 255));
                            maps.Add(new ColorMapEntry(srcCols[k * 2].R, srcCols[k * 2].G, srcCols[k * 2].B, c.R, c.G, c.B));
                            maps.Add(new ColorMapEntry(srcCols[k * 2 + 1].R, srcCols[k * 2 + 1].G, srcCols[k * 2 + 1].B, dark.Item1, dark.Item2, dark.Item3));
                        }
                        fx = new SpriteEffect("color-map", Maps: maps.ToArray());
                    }
                    else
                    {
                        var spr = tc.RawXml.Element("sprite") ?? throw new InvalidDataException($"{tc.Id}: missing <sprite>.");
                        picId = ResolvePictureId(spr, tc.Id);
                        (ox, oy) = ParsePair(spr.Attribute("origin")?.Value ?? "");
                        fx = ParseEffect(spr);
                    }
                    var levels = asym ? 16 : 8;
                    var slopes = asym ? 8 : 4;
                    for (var i = 0; i < levels; i++)
                        AddFrame(frames, $"level/{i}", picId, [(i % 8) * 32 + ox, (i / 8) * 32 + oy, 32, 32],
                            [0, 0], [0, 0, 0], 20, fx, tc.Id, tc.SourcePath, new() { ["angle"] = i });
                    for (var i = 0; i < slopes; i++)
                        AddFrame(frames, $"slope/{i}", picId, [i * 32 + ox, (asym ? 64 : 32) + oy, 32, 32],
                            [0, 0], [0, 0, 0], 20, fx, tc.Id, tc.SourcePath, new() { ["slope"] = i });
                }
                break;
            }

            case TrainContributionRecord tr:
            {
                handler = "train-composition";
                fields["price"] = tr.Price.ToString(CultureInfo.InvariantCulture);
                fields["fare"] = tr.Fare.ToString(CultureInfo.InvariantCulture);
                fields["amenity"] = tr.Amenity.ToString(CultureInfo.InvariantCulture);
                fields["effectiveAmenity"] = Math.Clamp(tr.Amenity, 50, 200);
                var sp = tr.Speed.ToLowerInvariant();
                fields["minutesPerVoxel"] = sp switch { "slow" => 4, "medium" => 3, "fast" => 2, "superb" => 1, _ => int.Parse(sp, CultureInfo.InvariantCulture) };
                fields["triprange"] = tr.TripRange.ToLowerInvariant() switch { "middle" => 1, "long" => 2, _ => 0 };
                if (tr.Patterns != null)
                {
                    fields["patterns"] = tr.Patterns.ToDictionary(kv => kv.Key.ToString(CultureInfo.InvariantCulture), kv => kv.Value.ToArray());
                }
                else
                {
                    var comp = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (tr.HeadCarRef != null) comp["head"] = tr.HeadCarRef;
                    comp["body"] = tr.BodyCarRef!;
                    if (tr.TailCarRef != null) comp["tail"] = tr.TailCarRef;
                    fields["composition"] = comp;
                }
                break;
            }

            case LandContributionRecord land:
            {
                var shortName = land.Implementation.Split('.')[^1];
                fields["price"] = land.Price.ToString(CultureInfo.InvariantCulture);
                if (land.Count.HasValue) fields["count"] = land.Count.Value.ToString(CultureInfo.InvariantCulture);
                if (land.Density.HasValue) fields["density"] = land.Density.Value.ToString(CultureInfo.InvariantCulture);
                switch (shortName)
                {
                    case "StaticLandBuilder":
                        handler = "land-0d";
                        // ExAV StaticLandBuilder uses load2D(spr, 1, 1, 0), so the sprite's "size" is ignored.
                        LoadDefaultSprites(frames, "land", land.RawXml.Element("sprite")!, land.Id, land.SourcePath, [1, 1, 0], "2d");
                        break;
                    case "RandomLandBuilder":
                        handler = "random-land";
                        fields["lands"] = (land.RawXml.Element("lands")?.Value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                        break;
                    case "FenceBuilder" or "FenceRemover":
                    {
                        handler = "fence";
                        var picEl = land.RawXml.Element("picture")!;
                        var picId = ResolvePictureId(picEl, land.Id);
                        var off = int.Parse(picEl.Attribute("offset")!.Value.Trim(), CultureInfo.InvariantCulture);
                        var fx = ParseEffect(land.RawXml);
                        string[] tags = ["left_back", "right_back", "right_front", "left_front"];
                        for (var i = 0; i < 4; i++)
                        {
                            var (x, y) = ParsePair(picEl.Element(tags[i])!.Value);
                            AddFrame(frames, i.ToString(CultureInfo.InvariantCulture), picId, [x, y, 32, 32], [0, off],
                                [0, 0, 0], i < 2 ? 0 : 40, fx, land.Id, land.SourcePath, new() { ["direction"] = i * 2 });
                        }
                        break;
                    }
                    case "ForestBuilder":
                    {
                        handler = "forest";
                        var (w, h) = ParsePair(land.RawXml.Element("size")!.Value);
                        var count = land.Count ?? throw new InvalidDataException($"{land.Id}: ForestBuilder missing <count>.");
                        w /= count;
                        var picId = ResolvePictureId(land.RawXml, land.Id);
                        var fx = ParseEffect(land.RawXml);
                        for (var i = 0; i < count; i++)
                            AddFrame(frames, $"tree/{i}", picId, [i * w, 0, w, h], [w / 2, h], [0, 0, 0], 20, fx,
                                land.Id, land.SourcePath, new() { ["pattern"] = i });
                        var ground = land.RawXml.Element("ground");
                        if (ground != null)
                        {
                            var gPic = ground.Element("picture")!;
                            var (gx, gy) = ParsePair(gPic.Attribute("origin")!.Value);
                            AddFrame(frames, "ground", ResolvePictureId(gPic, land.Id), [gx, gy, 32, 16], [0, 0],
                                [0, 0, 0], 0, ParseEffect(ground), land.Id, land.SourcePath, new());
                        }
                        break;
                    }
                    case "CreekBuilder":
                    {
                        handler = "creek";
                        int[] masks = [0, 10, 5, 15, 12, 6, 3, 9, 13, 14, 7, 11];
                        fields["connections"] = masks;
                        var picId = ResolvePictureId(land.RawXml, land.Id);
                        var fx = ParseEffect(land.RawXml);
                        for (var i = 0; i < 12; i++)
                            AddFrame(frames, i.ToString(CultureInfo.InvariantCulture), picId, [(i % 4) * 32, (i / 4) * 16, 32, 16],
                                [0, 0], [0, 0, 0], 20, fx, land.Id, land.SourcePath, new() { ["connections"] = masks[i] });
                        break;
                    }
                    case "RiceFieldBuilder":
                    {
                        handler = "rice";
                        var picEl = land.RawXml.Element("picture")!;
                        var (ox, oy) = ParsePair(picEl.Attribute("origin")!.Value);
                        var h = 16 + int.Parse(picEl.Attribute("offset")?.Value.Trim() ?? "0", CultureInfo.InvariantCulture);
                        var picId = ResolvePictureId(picEl, land.Id);
                        var fx = ParseEffect(land.RawXml);
                        (int X, int Y)[] pts = [(0, 0), (0, 16), (32, 0), (32, 16), (128, 16), (64, 16), (96, 0), (96, 16), (64, 0)];
                        for (var i = 0; i < pts.Length; i++)
                            AddFrame(frames, i.ToString(CultureInfo.InvariantCulture), picId, [ox + pts[i].X, oy + pts[i].Y, 32, h],
                                [0, 0], [0, 0, 0], 20, fx, land.Id, land.SourcePath, new() { ["x"] = i % 3, ["y"] = i / 3 });
                        break;
                    }
                    case "XVinylHouseBuilder" or "YVinylHouseBuilder":
                    {
                        handler = "vinyl";
                        var picEl = land.RawXml.Element("picture")!;
                        var x = int.Parse(picEl.Attribute("offset")!.Value.Trim(), CultureInfo.InvariantCulture);
                        fields["axis"] = shortName[0] == 'X' ? "x" : "y";
                        var picId = ResolvePictureId(picEl, land.Id);
                        var fx = ParseEffect(land.RawXml);
                        for (var i = 0; i < 3; i++)
                            AddFrame(frames, i.ToString(CultureInfo.InvariantCulture), picId, [x, i * 24, 32, 24],
                                [0, 8], [0, 0, 0], 20, fx, land.Id, land.SourcePath, new() { ["index"] = i });
                        break;
                    }
                }
                break;
            }

            case ElectricPoleContributionRecord ep:
            {
                handler = "electric-pole";
                var picId = ResolvePictureId(ep.SpriteXml, ep.Id);
                var fx = ParseEffect(ep.SpriteXml);
                for (var y = 0; y < 2; y++)
                    for (var x = 0; x < 2; x++)
                        AddFrame(frames, $"{x}/{y}", picId, [(y * 2 + x) * 32, 0, 32, 32], [0, 16],
                            [0, 0, 0], y != 0 ? 40 : 10, fx, ep.Id, ep.SourcePath, new() { ["axis"] = x, ["foreground"] = y != 0 });
                break;
            }

            case RailSignalContributionRecord sig:
            {
                handler = "signal";
                var onLeft = sig.Side == "left";
                var picId = ResolvePictureId(sig.PictureXml, sig.Id);
                for (var i = 0; i < 4; i++)
                {
                    var fg = onLeft ? (i is not (0 or 3)) : (i is 0 or 3);
                    AddFrame(frames, i.ToString(CultureInfo.InvariantCulture), picId, [i * 32, 0, 32, 24], [0, 8],
                        [0, 0, 0], fg ? 40 : 10, SpriteEffect.Simple, sig.Id, sig.SourcePath, new() { ["direction"] = i * 2 });
                }
                break;
            }

            case DummyCarContributionRecord dc:
            {
                handler = "dummy-car";
                var picId = ResolvePictureId(dc.SpriteXml, dc.Id);
                var (ox, oy) = ParsePair(dc.SpriteXml.Attribute("origin")!.Value);
                var off = int.Parse(dc.SpriteXml.Attribute("offset")!.Value.Trim(), CultureInfo.InvariantCulture);
                var vars = dc.SpriteXml.Element("variations")?.Elements("colorVariation").ToList()
                    ?? throw new InvalidDataException($"{dc.Id}: DummyCar missing colorVariation.");
                if (vars.Count == 0) throw new InvalidDataException($"{dc.Id}: DummyCar has no color variations.");
                for (var c = 0; c < vars.Count; c++)
                {
                    var fx = ParseEffect(vars[c]);
                    for (var axis = 0; axis < 2; axis++)
                        AddFrame(frames, $"{c}/{axis}", picId, [ox + axis * 32, oy, 32, 16 + off], [0, off],
                            [0, 0, 0], 40, fx, dc.Id, dc.SourcePath, new() { ["color"] = c, ["axis"] = axis });
                }
                fields["colors"] = vars.Count;
                fields["name"] = dc.Name ?? "";
                break;
            }

            case RoadContributionRecord rd:
            {
                handler = "road";
                var shortName = rd.Implementation.Split('.')[^1];
                var picId = ResolvePictureId(rd.PictureXml, rd.Id);
                (int X, int Y)[] locs = [(2, 4), (1, 4), (1, 1), (1, 3), (0, 1), (2, 0), (0, 2), (2, 3), (2, 1), (0, 0), (0, 3), (1, 0), (2, 2), (1, 2), (0, 4)];
                for (var i = 1; i <= 15; i++)
                {
                    int[] rect, anchor;
                    if (shortName == "A3RoadContribution")
                    {
                        var idx = i is 2 or 8 or 10 ? 0 : i is 1 or 4 or 5 ? 1 : 2;
                        rect = [idx * 32, 0, 32, 32]; anchor = [0, 16];
                    }
                    else
                    {
                        var (w, h) = ParsePair(rd.PictureXml.Attribute("size")!.Value);
                        var off = int.Parse(rd.PictureXml.Attribute("offset")!.Value.Trim(), CultureInfo.InvariantCulture);
                        var (gx, gy) = locs[i - 1];
                        rect = [gx * w, gy * h, w, h]; anchor = [0, off];
                    }
                    AddFrame(frames, i.ToString(CultureInfo.InvariantCulture), picId, rect, anchor,
                        [0, 0, 0], 20, SpriteEffect.Simple, rd.Id, rd.SourcePath, new() { ["connections"] = i });
                }
                if (rd.DiagonalXml is { } sheet)
                {
                    // Four columns. Rows 0-2: corners N+E, E+S, N+W, S+W, where the diagonal goes on at both sides,
                    // only at the N or S side, only at the E or W side. Rows 3-4: street N-S, rows 5-6: street E-W,
                    // numbered a+3b from 1 to 8: the diagonal beyond the N or W end (a) and beyond the S or E end (b)
                    // is 0 none, 1 turned to N or W, 2 turned to S or E. The client chooses (road-art.ts).
                    var sheetId = ResolvePictureId(sheet, $"{rd.Id}/diagonal");
                    var (w, h) = ParsePair(sheet.Attribute("size")!.Value);
                    var off = int.Parse(sheet.Attribute("offset")!.Value.Trim(), CultureInfo.InvariantCulture);
                    void AddDiagonal(int mask, int variant, int column, int row) =>
                        AddFrame(frames, $"{mask}/diagonal/{variant}", sheetId, [column * w, row * h, w, h], [0, off],
                            [0, 0, 0], 20, SpriteEffect.Simple, rd.Id, rd.SourcePath, new() { ["connections"] = mask, ["diagonal"] = variant });
                    int[] corners = [3, 6, 9, 12];
                    for (var row = 0; row < 3; row++)
                        for (var column = 0; column < 4; column++)
                            AddDiagonal(corners[column], row + 1, column, row);
                    for (var street = 0; street < 2; street++)
                        for (var variant = 1; variant <= 8; variant++)
                            AddDiagonal(street == 0 ? 5 : 10, variant, (variant - 1) % 4, 3 + 2 * street + (variant - 1) / 4);
                    if (rd.DiagonalJunctions)
                    {
                        // Row 7: dead ends N, E, S, W. Then the T junctions 7, 11, 13, 14, two rows each, and the crossing,
                        // four rows. The variant is the sides where a diagonal leaves, as connection bits, in ascending order.
                        for (var side = 0; side < 4; side++) AddDiagonal(1 << side, 1 << side, side, 7);
                        var first = 8;
                        foreach (var junction in (int[])[7, 11, 13, 14, 15])
                        {
                            var tile = 0;
                            for (var leaving = 1; leaving <= 15; leaving++)
                                if ((leaving & ~junction) == 0) { AddDiagonal(junction, leaving, tile % 4, first + tile / 4); tile++; }
                            first += (tile + 1) / 4;
                        }
                    }
                }
                break;
            }

            case SpecialRailContributionRecord sr:
            {
                handler = "special-rail";
                var shortName = sr.Implementation.Split('.')[^1];
                var res = shortName switch
                {
                    "BridgeRailContributionImpl" => "BridgeRail.bmp",
                    "TunnelRailContributionImpl" => "TunnelRail.bmp",
                    "StealSupportedRailContributionImpl" => "StealSupportedRail.bmp",
                    "TrainGarageContributionImpl" => "garage.bmp",
                    _ => throw new InvalidDataException($"{sr.Id}: unsupported specialRail '{shortName}'.")
                };
                var picId = $"{sr.Id}:{res}";
                if (shortName == "StealSupportedRailContributionImpl")
                {
                    for (var i = 0; i < 4; i++)
                        AddFrame(frames, i.ToString(CultureInfo.InvariantCulture), picId, [i * 32, 0, 32, 32], [0, 16],
                            [0, 0, 0], 10, SpriteEffect.Simple, sr.Id, sr.SourcePath, new() { ["index"] = i });
                }
                else
                {
                    var count = shortName == "BridgeRailContributionImpl" ? 6 : 2;
                    var h = shortName == "TrainGarageContributionImpl" ? 27 : 32;
                    var off = h - 16;
                    for (var i = 0; i < count; i++)
                    {
                        foreach (var stage in new[] { 10, 40 })
                        {
                            int[] rect = count == 6
                                ? [i * 32, stage == 40 ? 32 : 0, 32, h]
                                : [i * 32 + (stage == 40 ? 64 : 0), 0, 32, h];
                            AddFrame(frames, $"{i}/{stage}", picId, rect, [0, off], [0, 0, 0], stage,
                                SpriteEffect.Simple, sr.Id, sr.SourcePath, new() { ["index"] = i });
                        }
                    }
                    if (count == 6)
                    {
                        for (var y = 0; y < 2; y++)
                            for (var x = 0; x < 2; x++)
                                AddFrame(frames, $"pier/{x}/{y}", $"{sr.Id}:BridgePier.bmp", [x * 32, y * 32, 32, 32],
                                    [0, 16], [0, 0, 0], 0, SpriteEffect.Simple, sr.Id, sr.SourcePath, new());
                    }
                }
                break;
            }

            case SpecialStructureContributionRecord ss:
            {
                var shortName = ss.Implementation.Split('.')[^1];
                if (shortName == "TerraceContributionImpl")
                {
                    handler = "terrace";
                    AddFrame(frames, "terrace", "{2A333E1B-7AA0-4A96-A054-DAEEEB84F953}", [0, 1, 32, 23], [0, 7],
                        [0, 0, 0], 20, SpriteEffect.Simple, ss.Id, ss.SourcePath, new());
                }
                else
                {
                    handler = "procedural-world";
                    fields["diagnostic"] = "Source uses procedural terrain/PThreeDimStructure geometry, not a bitmap recipe.";
                }
                break;
            }

            case OptionalContributionRecord opt when opt.Type == "roadAccessory":
            {
                handler = "road-accessory";
                var spr = opt.RawXml.Element("sprite")!;
                var picId = ResolvePictureId(spr, opt.Id);
                var fx = ParseEffect(spr);
                for (var y = 0; y < 2; y++)
                    for (var x = 0; x < 2; x++)
                        AddFrame(frames, $"{x}/{y}", picId, [(y * 2 + x) * 32, 0, 32, 32], [0, 16],
                            [0, 0, 0], y != 0 ? 40 : 10, fx, opt.Id, opt.SourcePath, new() { ["axis"] = x, ["foreground"] = y != 0 });
                break;
            }
        }

        return new CompiledRecipe
        {
            Id = d.Id,
            PluginId = d.PluginId,
            SourcePath = d.SourcePath,
            Handler = handler,
            Fields = fields,
            Frames = frames
        };
    }

    public List<CompiledRecipe> CompileSystemGeometry(string systemGeometryJsonPath)
    {
        var picturesByPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pic in pictures.Values)
            foreach (var v in pic.Variants)
                picturesByPath.TryAdd(v.DayPath, pic.Id);

        using var doc = JsonDocument.Parse(File.ReadAllBytes(systemGeometryJsonPath));
        var root = doc.RootElement;
        var rows = new List<(string Id, string Path, int[] Rect, int[] Anchor, string Symbol, Dictionary<string, object>? Correction)>();

        foreach (var g in root.GetProperty("gallery").EnumerateArray())
        {
            var id = g.GetProperty("id").GetString()!;
            var path = g.GetProperty("path").GetString()!;
            var rect = g.GetProperty("rectangle").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var anchor = g.GetProperty("anchor").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var sym = g.GetProperty("sourceSymbol").GetString()!;
            Dictionary<string, object>? corr = null;
            if (g.TryGetProperty("sourceCorrection", out var sc))
                corr = new()
                {
                    ["issue"] = sc.GetProperty("issue").GetString()!,
                    ["originalRectangle"] = sc.GetProperty("originalRectangle").EnumerateArray().Select(x => x.GetInt32()).ToArray(),
                    ["reason"] = sc.GetProperty("reason").GetString()!
                };
            rows.Add((id, path, rect, anchor, sym, corr));
        }

        foreach (var p in root.GetProperty("patterns").EnumerateArray())
        {
            var id = "pattern/" + p.GetProperty("id").ToString();
            var sheet = "core/res/" + p.GetProperty("sheet").GetString()!;
            var rect = p.GetProperty("rectangle").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var anchor = p.GetProperty("anchor").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            rows.Add((id, sheet, rect, anchor, "RailPattern", null));
        }

        void Sys(string key, string res, int[] rect, int[] anchor, string sym) =>
            rows.Add((key, "core/res/" + res, rect, anchor, sym, null));

        Sys("pier/slopeNE", "BridgePier.png", [32, 0, 32, 32], [0, 16], "BridgePierVoxel.slopeNESprite");
        for (var side = 0; side < 2; side++)
            for (var left = 0; left < 5; left++)
                for (var right = 0; right < 5; right++)
                    Sys($"cliff/{side}/{left}/{right}", "Cliff.png", [side * 16 + right * 32, left * 24, 16, 24], [0, 8], "MountainVoxel.initCliffSprites");
        for (var dir = 0; dir < 4; dir++)
            for (var door = 0; door < 2; door++)
            {
                var idx = door != 0 && dir >= 2 ? dir + 2 : dir;
                Sys($"construction/fence/{dir}/{door}", "ConstructionFence.png", [idx * 32, 0, 32, 32], [0, 16], "ConstructionSite.VoxelImpl");
            }
        (int[] R, int[] A)[] ground =
        [
            ([96, 1, 32, 16], [0, 0]), ([64, 17, 32, 16], [0, 0]), ([96, 17, 32, 16], [0, 0]),
            ([64, 0, 32, 17], [0, 1]), ([0, 0, 32, 47], [0, 31]), ([32, 0, 32, 47], [0, 31]), ([96, 33, 32, 24], [0, 8])
        ];
        for (var i = 0; i < ground.Length; i++)
            Sys($"construction/ground/{i}", "ConstructionGround.png", ground[i].R, ground[i].A, "ConstructionSite.VoxelImpl");
        string[] codes = ["0011", "1011", "1001", "0000", "0111", "1111", "1101", "0101", "0110", "1110", "1100", "1010", "0010", "0100", "1000", "0001"];
        for (var level = 0; level < 3; level++)
            for (var i = 0; i < codes.Length; i++)
                Sys($"construction/bones/{level}/{codes[i]}", "ConstructionBones.png", [level * 128 + (i % 4) * 32, (i / 4) * 32, 32, 32], [0, 16], "ConstructionSite.VoxelImpl");
        (int[] R, int[] A)[] walls = [([0, 0, 16, 32], [0, 16]), ([16, 0, 16, 32], [-16, 16]), ([16, 32, 16, 32], [-16, 16]), ([0, 32, 16, 32], [0, 16])];
        for (var i = 0; i < walls.Length; i++)
            Sys($"construction/wall/{i}", "ConstructionWall.png", walls[i].R, walls[i].A, "ConstructionSite.VoxelImpl");

        var result = new List<CompiledRecipe>(rows.Count);
        foreach (var row in rows)
        {
            if (!picturesByPath.TryGetValue(row.Path, out var picId))
                throw new InvalidDataException($"Unbound system recipe path '{row.Path}' for 'system:{row.Id}'.");
            var frames = new List<CompiledFrame>();
            AddFrame(frames, row.Id, picId, row.Rect, row.Anchor, [0, 0, 0], 20, SpriteEffect.Simple, "system:" + row.Id, row.Path, new());
            result.Add(new CompiledRecipe
            {
                Id = "system:" + row.Id,
                PluginId = "system",
                SourcePath = row.Path,
                Handler = "source-geometry",
                SourceSymbol = row.Symbol,
                Frames = frames,
                SourceCorrection = row.Correction
            });
        }
        return result;
    }

    /// <param name="pictureOwner">The contribution an inline (unreferenced) picture belongs to, when it is
    /// not <paramref name="contribId"/>: a GenericStructure child draws its parent's inline picture.</param>
    private void LoadDefaultSprites(List<CompiledFrame> frames, string key, XElement node, string contribId, string sourcePath, int[] dims, string mode,
        string? pictureOwner = null)
    {
        var loader = node.Attribute("loader")?.Value.Trim() ?? "default";
        if (loader != "default") throw new InvalidDataException($"{contribId}: unsupported sprite loader '{loader}'.");
        var picId = ResolvePictureId(node, pictureOwner ?? contribId);
        var fx = ParseEffect(node);
        var (ox, oy) = ParsePair(node.Attribute("origin")?.Value ?? "");
        var records = new List<(int[] Cell, int[]? Rect, int[]? Anchor, bool Invisible)>();

        int X = dims[0], Y = dims[1], Z = dims[2];
        var map = new Dictionary<(int, int, int), (int[] Cell, int[]? Rect, int[]? Anchor, bool Invisible)>();
        void Emit(int x, int y, int z, int[] rect, int[] anchor) =>
            map[(x, y, z)] = ([x, y, z], rect, anchor, rect[3] == 0);

        if (mode == "2d")
        {
            var h = int.Parse(node.Attribute("offset")?.Value.Trim() ?? Z.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            var maxh = int.Parse(node.Attribute("height")?.Value.Trim() ?? int.MaxValue.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            for (var y = 0; y < Y; y++)
                for (var x = 0; x < X; x++)
                    Emit(x, y, 0, [(x + y) * 16 + ox, oy, 32, Math.Min(maxh, h + 16 + (y - x) * 8)], [0, h + (y - x) * 8]);
        }
        else if (mode == "3d" && Z > 0)
        {
            var h = int.Parse(node.Attribute("offset")?.Value.Trim() ?? (((Z * 2) + (X - 1)) * 8).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            for (var y = 0; y < Y; y++)
                for (var x = 0; x < X; x++)
                {
                    int vx = (x + y) * 16 + ox, vy = oy + h - 16 * (Z - 1) + (y - x) * 8;
                    int sx = vx, sy = vy, w = 32, hh = 16;
                    if (y == 0 || x == X - 1)
                    {
                        sy -= 16; hh += 16;
                        if (y == 0 && x == X - 1) { }
                        else if (y == 0 && Y > 1) w = 16;
                        else if (x == X - 1 && X > 1) { sx += 16; w -= 16; }
                    }
                    if (sy < 0) { hh = Math.Max(0, hh + sy); sy = 0; }
                    Emit(x, y, Z - 1, [sx, sy, w, hh], [vx - sx, vy - sy]);
                }
            if (Z > 1)
            {
                for (var y = 0; y < Y; y++)
                    for (var x = 0; x < X; x++)
                    {
                        if (x != 0 && y != Y - 1) continue;
                        int vx = (x + y) * 16 + ox, vy = oy + h + (y - x) * 8;
                        int sx = vx, sy = vy - (Z - 2) * 16 - 8;
                        int w = (x == 0 && y == Y - 1) ? 32 : 16;
                        if (x != 0) sx += 16;
                        Emit(x, y, 0, [sx, sy, w, 16 * (Z - 1) + 8], [vx - sx, vy - sy]);
                    }
            }
            for (var z = 0; z < Z; z++)
                for (var y = 0; y < Y; y++)
                    for (var x = 0; x < X; x++)
                        if (!map.ContainsKey((x, y, z)))
                            map[(x, y, z)] = ([x, y, z], null, null, true);
        }
        records.AddRange(map.Values);

        for (var i = 0; i < records.Count; i++)
        {
            var r = records[i];
            if (r.Invisible)
                frames.Add(new CompiledFrame { Key = $"{key}/{i}", Cell = r.Cell, Status = "invisible" });
            else
                AddFrame(frames, $"{key}/{i}", picId, r.Rect!, r.Anchor!, r.Cell, 20, fx, contribId, sourcePath, new());
        }
    }

    private void AddFrame(
        List<CompiledFrame> frames, string key, string pictureId, int[] rect, int[] anchor, int[] cell,
        int stage, SpriteEffect fx, string contribId, string sourcePath, Dictionary<string, object> selector)
    {
        if (!pictures.TryGetValue(pictureId, out var pic))
            throw new InvalidDataException($"{contribId}: unresolved picture '{pictureId}'.");
        var failures = new List<string>();
        int x = rect[0], y = rect[1], w = rect[2], h = rect[3];
        foreach (var v in pic.Variants)
        {
            foreach (var (light, path) in new[] { ("day", v.DayPath), ("night", v.NightPath) })
            {
                var (aw, ah) = assetDims[path];
                if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > aw || y + h > ah)
                    failures.Add($"{v.Season}/{light}");
            }
        }
        if (failures.Count > 0)
        {
            warnings.Add(new PluginLoadIssue("warning", sourcePath, null, contribId,
                $"Crop rectangle [{x},{y},{w},{h}] in frame '{key}' exceeds picture '{pictureId}' bounds ({string.Join(", ", failures)})."));
        }
        frames.Add(new CompiledFrame
        {
            Key = key,
            PictureId = pictureId,
            Rectangle = rect,
            Anchor = anchor,
            Cell = cell,
            Stage = stage,
            Effect = fx,
            Selector = selector,
            Status = failures.Count > 0 ? "invalid-source-crop" : "ready",
            InvalidVariants = failures.Count > 0 ? failures : null
        });
    }

    private string ResolvePictureId(XElement node, string currentContribId)
    {
        var pic = node.Name.LocalName == "picture" ? node : node.Element("picture")
            ?? throw new InvalidDataException($"{currentContribId}: missing <picture>.");
        var r = pic.Attribute("ref")?.Value.Trim();
        var id = string.IsNullOrEmpty(r) ? currentContribId : r;
        if (!pictures.ContainsKey(id))
            throw new InvalidDataException($"{currentContribId}: unresolved picture reference '{id}'.");
        return id;
    }

    private static SpriteEffect ParseEffect(XElement node)
    {
        var factory = node.Element("spriteType") ?? node.Element("colorVariation");
        if (factory == null) return SpriteEffect.Simple;
        return ParseSpriteTypeElement(factory);
    }

    public static SpriteEffect ParseSpriteTypeElement(XElement factory)
    {
        if (factory.Name.LocalName == "colorVariation")
        {
            if (factory.Element("spriteType") is { } nested)
                factory = nested;
            else if (factory.Attribute("name") == null && !factory.HasElements)
                return SpriteEffect.Simple;
        }
        var name = factory.Attribute("name")?.Value.Trim() ?? "";
        if (name == "default") return SpriteEffect.Simple;
        if (name == "colorMapped")
        {
            var maps = factory.Elements("map").Select(m =>
            {
                var fromAttr = m.Attribute("from")?.Value
                    ?? throw new InvalidDataException("<map> element is missing required 'from' attribute.");
                var toAttr = m.Attribute("to")?.Value
                    ?? throw new InvalidDataException("<map> element is missing required 'to' attribute.");
                var s = ParseColor(fromAttr);
                var t = ParseColor(toAttr);
                return new ColorMapEntry(s.R, s.G, s.B, t.R, t.G, t.B);
            }).ToArray();
            return new SpriteEffect("color-map", Maps: maps);
        }
        if (name == "hueTransform")
        {
            var targets = new (byte R, byte G, byte B)?[3];
            foreach (var m in factory.Elements("map"))
            {
                var src = m.Attribute("from")?.Value.Trim()
                    ?? throw new InvalidDataException("<map> element is missing required 'from' attribute.");
                var toAttr = m.Attribute("to")?.Value
                    ?? throw new InvalidDataException("<map> element is missing required 'to' attribute.");
                var parts = src.Split(',');
                var idx = parts.Length == 3 && parts.Contains("*")
                    ? Array.IndexOf(parts, "*")
                    : src.ToLowerInvariant() switch { "r" or "red" => 0, "g" or "green" => 1, "b" or "blue" => 2, _ => -1 };
                if (idx < 0) throw new InvalidDataException($"Invalid hue mask '{src}'.");
                targets[idx] = ParseColor(toAttr);
            }
            return new SpriteEffect("hue", HueTargets: targets);
        }
        throw new InvalidDataException($"Unsupported spriteType '{name}'.");
    }

    private static (int X, int Y) ParsePair(string raw)
    {
        var p = raw.Split(',');
        if (p.Length != 2) throw new InvalidDataException($"Expected 'x,y', got '{raw}'.");
        return (int.Parse(p[0].Trim(), CultureInfo.InvariantCulture), int.Parse(p[1].Trim(), CultureInfo.InvariantCulture));
    }

    private static (byte R, byte G, byte B) ParseColor(string raw)
    {
        var p = raw.Split(',');
        if (p.Length != 3) throw new InvalidDataException($"Expected 'r,g,b', got '{raw}'.");
        return (byte.Parse(p[0].Trim(), CultureInfo.InvariantCulture),
            byte.Parse(p[1].Trim(), CultureInfo.InvariantCulture),
            byte.Parse(p[2].Trim(), CultureInfo.InvariantCulture));
    }
}
