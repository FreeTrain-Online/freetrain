using System.Collections.Immutable;
using System.Text.Json;
using System.Xml.Linq;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content.Loader;

public sealed record PluginLoadIssue(string Severity, string File, int? Line, string? ContributionId, string Message)
{
    public override string ToString()
    {
        var loc = Line.HasValue ? $"{File}:{Line.Value}" : File;
        var who = string.IsNullOrEmpty(ContributionId) ? "" : $" [{ContributionId}]";
        return $"{Severity}: {loc}{who}: {Message}";
    }
}

public sealed class PluginLoadException : Exception
{
    public ImmutableArray<PluginLoadIssue> Issues { get; }

    public PluginLoadException(IEnumerable<PluginLoadIssue> issues)
        : base(string.Join("\n", issues.Select(i => i.ToString())))
    {
        Issues = issues.ToImmutableArray();
    }
}

public sealed record PluginSetExclusion(string PluginId, string Reason);
public sealed record PluginSetXmlInclude(string ManifestPath, string EntityName, string TargetPath);

public sealed record PluginSetManifest(
    string RootDirectory,
    string Id,
    string Version,
    string PluginsRoot,
    string Discovery,
    string Encoding,
    PluginCredits Credits,
    ImmutableArray<string> NoticePaths,
    ImmutableArray<PluginSetExclusion> Exclusions,
    ImmutableArray<PluginSetXmlInclude> XmlIncludes);

public sealed record LocalizationEntry(string Source, string Text);

public sealed record PluginLocalizations(
    string SourceLocale,
    Dictionary<string, Dictionary<string, LocalizationEntry>> Locales);

public sealed record CategoryMembership(string ById, bool Hide);

public sealed record PictureOverrideSpec(string When, string? Src, string? NightSrc);

public sealed record ParsedPictureSpec(string Src, string? NightSrc, ImmutableArray<PictureOverrideSpec> SeasonOverrides);

public sealed record RawXmlElement(string Tag, Dictionary<string, string> Attributes, string Text, List<RawXmlElement> Children);

public abstract record TypedContribution(
    string Id,
    string PluginId,
    string Type,
    string Implementation,
    string SourcePath,
    int Line,
    ImmutableArray<CategoryMembership> Categories,
    string? Name = null,
    string? Group = null,
    string? Subgroup = null,
    string? Description = null,
    string? Author = null);

public sealed record PictureContributionRecord(
    string Id, string PluginId, string SourcePath, int Line,
    ParsedPictureSpec Picture)
    : TypedContribution(Id, PluginId, "picture", "freetrain.contributions.common.PictureContribution", SourcePath, Line, []);

/// <summary>
/// Marks a commercial or variable-height record that a GenericStructure registered rather than
/// its manifest: ExAV <c>GenericStructureContribution.loadSprites</c> child <c>{parent}-{color}:{sprite}</c>.
/// <see cref="Overlay"/> is the variable-height <c>middle/@overlay</c> flag that only the generic
/// constructor reads.
/// </summary>
public sealed record GenericStructureChild(string ParentId, int Color, int Sprite, bool Overlay = false);

public sealed record CommercialContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Group, string? Subgroup, long Price, int SizeX, int SizeY, int Height,
    bool ComputerCannotBuild, bool PlayerCannotBuild, Population? Population, XElement SpriteXml,
    GenericStructureChild? Generated = null)
    : TypedContribution(Id, PluginId, "commercial", "freetrain.contributions.structs.CommercialStructureContribution", SourcePath, Line, Categories, Name, Group, Subgroup);

public sealed record VarHeightBuildingContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Group, string? Subgroup, long Price, int SizeX, int SizeY, int MinHeight, int MaxHeight,
    bool ComputerCannotBuild, bool PlayerCannotBuild, Population? Population, XElement PicturesXml,
    GenericStructureChild? Generated = null)
    : TypedContribution(Id, PluginId, "varHeightBuilding", "freetrain.contributions.structs.VarHeightBuildingContribution", SourcePath, Line, Categories, Name, Group, Subgroup);

/// <summary>
/// The GenericStructure parent kept as a selector record: the colors and sprite nodes its children
/// were expanded from, and ExAV's per-facing sprite table. It is never a city structure itself.
/// </summary>
public sealed record GenericStructureContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string? Group, string? Design, bool Variable, long Price, int SizeX, int SizeY, int MinHeight, int MaxHeight,
    int Colors, int Sprites, ImmutableArray<int> Directions, ImmutableArray<bool> Opposite,
    bool ComputerCannotBuild, bool PlayerCannotBuild, Population? Population, XElement RawXml)
    : TypedContribution(Id, PluginId, "GenericStructure", "freetrain.contributions.structs.GenericStructureContribution", SourcePath, Line, Categories, Name, Group)
{
    public string ChildId(int color, int sprite) => GenericStructureExpansion.ChildId(Id, color, sprite);
}

public sealed record HalfVoxelContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Group, string? Subgroup, long Price, int Height,
    bool ComputerCannotBuild, bool PlayerCannotBuild, Population? Population, XElement SpriteXml)
    : TypedContribution(Id, PluginId, "HalfVoxelStructure", "freetrain.world.structs.hv.HalfVoxelContribution", SourcePath, Line, Categories, Name, Group, Subgroup);

public sealed record StationContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Group, long Price, long OperationCost, int SizeX, int SizeY, int Height, XElement SpriteXml)
    : TypedContribution(Id, PluginId, "station", "freetrain.contributions.rail.StationContribution", SourcePath, Line, Categories, Name, Group);

public sealed record RailStationaryContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Group, long Price, int SizeX, int SizeY, int Height, XElement SpriteXml)
    : TypedContribution(Id, PluginId, "railStationary", "freetrain.contributions.rail.RailStationaryContribution", SourcePath, Line, Categories, Name, Group);

public sealed record RailSignalContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Side, XElement PictureXml, string SignalType = "railSignal")
    : TypedContribution(Id, PluginId, SignalType, "freetrain.world.rail.signal.RailSignalContribution", SourcePath, Line, Categories, Name)
{
    // The four types share the picture layout and recipe; only the rail binding tells their rules apart.
    internal string RailHandler => SignalType == "railSignal" ? "signal" : SignalType.ToLowerInvariant();
}

public sealed record ElectricPoleContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, XElement SpriteXml)
    : TypedContribution(Id, PluginId, "electricPole", "freetrain.world.rail.electricpole.ElectricPoleContribution", SourcePath, Line, Categories, Name);

public sealed record SpecialRailContributionRecord(
    string Id, string PluginId, string Implementation, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name)
    : TypedContribution(Id, PluginId, "specialRail", Implementation, SourcePath, Line, Categories, Name);

public sealed record RoadContributionRecord(
    string Id, string PluginId, string Implementation, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Description, string Style, string Sidewalk, int Lanes, bool StraightCorners, XElement? DiagonalXml, bool DiagonalJunctions, XElement PictureXml)
    : TypedContribution(Id, PluginId, "road", Implementation, SourcePath, Line, Categories, Name, Description: Description);

public sealed record DummyCarContributionRecord(
    string Id, string PluginId, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string? Group, XElement SpriteXml)
    : TypedContribution(Id, PluginId, "DummyCar", "freetrain.world.road.dummycar.DummyCarContribution", SourcePath, Line, Categories, Name, Group);

public sealed record LandContributionRecord(
    string Id, string PluginId, string Implementation, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, string Group, long Price, int GridX, int GridY, int? Count, int? Density,
    bool ComputerCannotBuild, bool PlayerCannotBuild, Population? Population, XElement RawXml)
    : TypedContribution(Id, PluginId, "land", Implementation, SourcePath, Line, Categories, Name, Group);

public sealed record TrainCarContributionRecord(
    string Id, string PluginId, string Implementation, string SourcePath, int Line,
    int Capacity, int SeatedCapacity, string? BaseCarRef, XElement RawXml)
    : TypedContribution(Id, PluginId, "trainCar", Implementation, SourcePath, Line, []);

public sealed record TrainContributionRecord(
    string Id, string PluginId, string Implementation, string SourcePath, int Line,
    string Company, string TrainType, string Name, string Author, string Description,
    int Price, string Speed, int Fare, int Amenity, string TripRange,
    string? HeadCarRef, string? BodyCarRef, string? TailCarRef,
    Dictionary<int, ImmutableArray<string>>? Patterns, XElement RawXml)
    : TypedContribution(Id, PluginId, "train", Implementation, SourcePath, Line, [], Name, Description: Description, Author: Author);

public sealed record ColorMapTrainPictureContributionRecord(
    string Id, string PluginId, string SourcePath, int Line,
    string Name, string Author, XElement RawXml)
    : TypedContribution(Id, PluginId, "colorMapTrainPicture", "freetrain.contributions.train.ColoredTrainPictureContribution", SourcePath, Line, [], Name, Author: Author);

public sealed record TrainDepartureBellContributionRecord(
    string Id, string PluginId, string SourcePath, int Line,
    string Name, string SoundHref)
    : TypedContribution(Id, PluginId, "trainDepartureBell", "freetrain.contributions.sound.DepartureBellContribution", SourcePath, Line, [], Name);

public sealed record BgmContributionRecord(
    string Id, string PluginId, string SourcePath, int Line,
    string Name, string Author, string Href, BgmRecording? Recording)
    : TypedContribution(Id, PluginId, "bgm", "freetrain.contributions.sound.BGMContribution", SourcePath, Line, [], Name, Author: Author);

public sealed record BgmRecording(int PeriodFrames, int MarginFrames, string Sha256, long Bytes,
    string? Bank = null, string? Renderer = null, string? RendererVersion = null);

/// <summary>
/// A browser UI color scheme (no ExAV counterpart). Colors are the surface roles that the web client
/// maps to its <c>--ui-*</c> CSS properties; text, focus and danger colors are fixed in the client.
/// <c>Tiles</c> maps the roles that repeat a bitmap to its path in the plugin directory.
/// </summary>
public sealed record ColorSchemeContributionRecord(
    string Id, string PluginId, string SourcePath, int Line,
    string Name, ColorSchemeColors Colors, ImmutableSortedDictionary<string, string> Tiles)
    : TypedContribution(Id, PluginId, "colorScheme", "", SourcePath, Line, [], Name);

/// <summary>Each color is an <c>#rrggbb</c> string. A tiled role has its bitmap's average color.</summary>
public sealed record ColorSchemeColors(
    string MenuBar, string WindowBackground, string PrimaryButton,
    string AlternativeButton, string InactiveButton, string TitleBar);

public sealed record SpecialStructureContributionRecord(
    string Id, string PluginId, string Implementation, string SourcePath, int Line, ImmutableArray<CategoryMembership> Categories,
    string Name, XElement RawXml)
    : TypedContribution(Id, PluginId, "specialStructure", Implementation, SourcePath, Line, Categories, Name);

public sealed record ColorLibraryContributionRecord(
    string Id, string PluginId, string SourcePath, int Line,
    string Name, ImmutableArray<(byte R, byte G, byte B)> Colors)
    : TypedContribution(Id, PluginId, "ColorLibrary", "freetrain.contributions.common.ColorLibrary", SourcePath, Line, [], Name);

public sealed record CoreMetaContributionRecord(
    string Id, string PluginId, string Type, string Implementation, string SourcePath, int Line,
    string? Name, string? FactoryTargetName, string? FactoryTargetImplementation,
    Population? Population, int Capacity, int SizeX, int SizeY, int Height, long Price,
    XElement RawXml, ImmutableArray<CategoryMembership> Categories)
    : TypedContribution(Id, PluginId, Type, Implementation, SourcePath, Line, Categories, Name);

public sealed record OptionalContributionRecord(
    string Id, string PluginId, string Type, string Implementation, string SourcePath, int Line,
    ImmutableArray<CategoryMembership> Categories, string? Name, XElement RawXml)
    : TypedContribution(Id, PluginId, Type, Implementation, SourcePath, Line, Categories, Name);

/// <summary>ExAV Terrain Loader's fixed map: a heightmap image with its world size and water level.</summary>
public sealed record FixedHeightmapContributionRecord(
    string Id, string PluginId, string Implementation, string SourcePath, int Line,
    string? Name, string? Description, string? Author, string ImageHref, int SizeX, int SizeY, int Height, int WaterLevel)
    : TypedContribution(Id, PluginId, "terrainOnlyNewGame", Implementation, SourcePath, Line, [], Name, Description: Description, Author: Author);

public sealed record ParsedPluginManifest(
    string Id,
    string DirectoryPath,
    string SourcePath,
    string Title,
    string Author,
    string Homepage,
    string Version,
    ImmutableArray<string> Dependencies,
    ImmutableArray<TypedContribution> Contributions,
    ImmutableArray<CoreMetaContributionRecord> Factories,
    PluginLocalizations? Localizations,
    XElement RootXml);
