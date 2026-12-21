using System.Collections.Immutable;
using System.Globalization;
using System.Xml.Linq;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content.Loader;

/// <summary>
/// Preparation-time port of ExAV (pinned 883cf7d) <c>GenericStructureContribution</c>
/// (<c>trunk/plugins/jp.co.tripod.chiname.lib.generic/GenericStructureContribution.cs</c>).
/// A GenericStructure is expansion, not a structure kind: <c>loadSprites</c> registers one child per
/// color <c>i</c> and sprite node <c>j</c> with ID <c>{parent}-{i}:{j}</c>. Each child is an ordinary
/// <c>CommercialStructureContribution</c> (<c>&lt;sprite&gt;</c>/<c>&lt;picture&gt;</c>) or
/// <c>VarHeightBuildingContribution</c> (<c>&lt;sprites&gt;</c>/<c>&lt;pictures&gt;</c>) built by the
/// generic (<c>AbstractExStructure</c>) constructors, so the port's existing fixed and variable city
/// handlers bind it unchanged. The parent stays as a selector record.
/// </summary>
public static class GenericStructureExpansion
{
    public const string Type = "GenericStructure";

    public static string ChildId(string parentId, int color, int sprite) =>
        parentId + "-" + color.ToString(CultureInfo.InvariantCulture) + ":" + sprite.ToString(CultureInfo.InvariantCulture);

    /// <summary>Parses the parent and builds its children, in ExAV's color-major registration order.</summary>
    public static (GenericStructureContributionRecord Parent, ImmutableArray<TypedContribution> Children) Parse(
        XElement cel, string id, string pluginId, string sourcePath, int line,
        ImmutableArray<CategoryMembership> categories, Population? population)
    {
        // loadPrimitiveParams
        string? Text(string tag) => cel.Element(tag)?.Value.Trim();
        var name = Text("name");
        var group = Text("group");
        // StructureContribution.EntityBuilderInternal: <name>, else <group>, else a FormatException.
        var displayName = !string.IsNullOrEmpty(name) ? name : !string.IsNullOrEmpty(group) ? group
            : throw new InvalidDataException("<name> and <group> are both missing.");
        var design = Text("design");
        var price = long.Parse(Text("price") ?? throw new InvalidDataException("Missing <price>."), NumberStyles.Integer, CultureInfo.InvariantCulture);
        if (price < 0) throw new InvalidDataException($"<price> value {price} is negative.");
        var sizeText = Text("size") ?? throw new InvalidDataException("Missing <size>.");
        var sizeParts = sizeText.Split(',');
        if (sizeParts.Length != 2) throw new InvalidDataException($"<size> expected 'x,y', got '{sizeText}'.");
        var sizeX = Bounded(sizeParts[0], "size", 1, 32);
        var sizeY = Bounded(sizeParts[1], "size", 1, 32);
        // minHeight defaults to 2 and is read only beside <maxHeight>; <height> is the fixed fallback.
        int minHeight = 2, maxHeight;
        if (Text("maxHeight") is { } max)
        {
            maxHeight = Bounded(max, "maxHeight", 1, 256);
            if (Text("minHeight") is { } min) minHeight = Bounded(min, "minHeight", 1, 256);
        }
        else
        {
            maxHeight = Bounded(Text("height") ?? throw new InvalidDataException("Missing <maxHeight> or <height>."), "height", 1, 256);
        }

        // loadSprites: <spriteType>/<colorVariation> are colors; <picture>/<sprite> (BASIC) and
        // <pictures>/<sprites> (VARHEIGHT) are sprite nodes. Mixing the two families is a FormatException.
        var colors = new List<XElement>();
        var sprites = new List<XElement>();
        bool? variable = null;
        foreach (var child in cel.Elements())
        {
            switch (child.Name.LocalName)
            {
                case "spriteType" or "colorVariation":
                    colors.Add(child);
                    break;
                case "picture" or "sprite":
                    if (variable == true) throw new InvalidDataException("<sprite> tag is not available together with <pictures> or <sprites> tags.");
                    variable = false;
                    sprites.Add(child);
                    break;
                case "pictures" or "sprites":
                    if (variable == false) throw new InvalidDataException($"<{child.Name.LocalName}> tag is not available together with <sprite> tag.");
                    variable = true;
                    sprites.Add(child);
                    break;
            }
        }
        if (sprites.Count == 0) throw new InvalidDataException("GenericStructure declares no sprite nodes.");
        var isVariable = variable == true;
        if (isVariable && minHeight > maxHeight)
            throw new InvalidDataException($"<minHeight> {minHeight} exceeds <maxHeight> {maxHeight}.");
        // ExAV appends e.FirstChild.Clone() when no color exists: a non-color node that changes
        // nothing in the sprite loaders. One uncolored variant is the same result.
        var colorCount = Math.Max(1, colors.Count);

        var directions = new int[8];
        Array.Fill(directions, -1);
        var defaultSprite = sprites.Count;
        var opposite = new bool[sprites.Count];
        for (var j = 0; j < sprites.Count; j++)
        {
            if (ParseDirection(sprites[j], j, directions) == 0 && defaultSprite > j) defaultSprite = j;
            opposite[j] = sprites[j].Attribute("opposite")?.Value == "true";
        }
        // ExAV leaves defaultDir at dirMax (an out-of-range index) when every sprite names a facing.
        // Adapted: such facings fall back to the first sprite so the table stays a valid index.
        if (defaultSprite == sprites.Count) defaultSprite = 0;
        for (var d = 0; d < directions.Length; d++)
            if (directions[d] == -1) directions[d] = defaultSprite;

        var computer = cel.Element("computerCannotBuild") != null;
        var player = cel.Element("playerCannotBuild") != null;
        var parent = new GenericStructureContributionRecord(id, pluginId, sourcePath, line, categories,
            displayName, group, string.IsNullOrEmpty(design) ? null : design, isVariable, price, sizeX, sizeY,
            isVariable ? minHeight : maxHeight, maxHeight, colorCount, sprites.Count, [.. directions], [.. opposite],
            computer, player, population, cel);

        var children = ImmutableArray.CreateBuilder<TypedContribution>(colorCount * sprites.Count);
        for (var i = 0; i < colorCount; i++)
        {
            var color = colors.Count > 0 ? colors[i] : null;
            for (var j = 0; j < sprites.Count; j++)
            {
                var childId = ChildId(id, i, j);
                // FixedSizeStructureContribution / VarHeightBuildingContribution(AbstractExStructure, …, opposite).
                var (cx, cy) = opposite[j] ? (sizeY, sizeX) : (sizeX, sizeY);
                var sprite = new XElement(sprites[j]);
                if (isVariable)
                {
                    // createPrimitiveContrib: the color is appended to every child of the sprite node.
                    if (color != null) foreach (var part in sprite.Elements()) part.Add(new XElement(color));
                    var overlay = sprite.Element("middle")?.Attribute("overlay")?.Value == "true";
                    children.Add(new VarHeightBuildingContributionRecord(childId, pluginId, sourcePath, line, [],
                        displayName, group ?? displayName, null, price, cx, cy, minHeight, maxHeight, computer, player, population, sprite,
                        new GenericStructureChild(id, i, j, overlay)));
                }
                else
                {
                    if (color != null) sprite.Add(new XElement(color));
                    children.Add(new CommercialContributionRecord(childId, pluginId, sourcePath, line, [],
                        displayName, group ?? displayName, null, price, cx, cy, maxHeight, computer, player, population, sprite,
                        new GenericStructureChild(id, i, j)));
                }
            }
        }
        return (parent, children.MoveToImmutable());
    }

    /// <summary>
    /// <c>parseDirection</c>: records sprite <paramref name="index"/> for every facing its
    /// <c>&lt;direction front="…"&gt;</c> tags name (NORTH 0, EAST 2, SOUTH 4, WEST 6; ALL is all four)
    /// and returns how many facing names it read.
    /// </summary>
    private static int ParseDirection(XElement sprite, int index, int[] table)
    {
        var count = 0;
        foreach (var direction in sprite.Elements("direction"))
        {
            var front = direction.Attribute("front")?.Value ?? throw new InvalidDataException("<direction> requires a 'front' attribute.");
            foreach (var name in front.ToUpperInvariant().Split('|'))
            {
                count++;
                switch (name)
                {
                    case "ALL": table[0] = table[2] = table[4] = table[6] = index; break;
                    case "NORTH": table[0] = index; break;
                    case "EAST": table[2] = index; break;
                    // ExAV compares against the misspelled "SOURTH", so front="south" never binds a
                    // sprite. Adapted: the obvious spelling binds SOUTH; ALL already covered it.
                    case "SOUTH" or "SOURTH": table[4] = index; break;
                    case "WEST": table[6] = index; break;
                }
            }
        }
        return count;
    }

    private static int Bounded(string raw, string tag, int min, int max)
    {
        var value = int.Parse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        if (value < min || value > max) throw new InvalidDataException($"<{tag}> value {value} out of range [{min}..{max}].");
        return value;
    }
}
