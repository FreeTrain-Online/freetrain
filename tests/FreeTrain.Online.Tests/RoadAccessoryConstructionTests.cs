using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Content.Loader;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// ExAV RoadAccessory with the owner-approved adaptations of 29 December 2026 (the rules of cars).
// The bundled plugins declare no road accessory, so a synthetic optional set supplies two.
public sealed class RoadAccessorySet : IDisposable
{
    public const string Pack = "test-road-accessory", BusStop = "{TEST-BUS-STOP}", Torii = "{TEST-TORII}", Car = "{TEST-CAR}";
    private readonly string root = Path.Combine(Path.GetTempPath(), "ft-road-accessory-" + Guid.NewGuid().ToString("N"));
    public string PackDirectory { get; }
    public OptionalPluginRegistry Registry { get; }
    public RailwayProfile Profile => Registry.Profile;

    public RoadAccessorySet()
    {
        var set = Path.Combine(root, Pack);
        var plugin = Path.Combine(set, "plugins", "com.example.road");
        Directory.CreateDirectory(plugin);
        File.WriteAllText(Path.Combine(set, "NOTICE.txt"), "Example notice\n");
        File.WriteAllText(Path.Combine(set, "plugin-set.xml"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <plugin-set schemaVersion="1" id="{Pack}" version="1.0.0">
              <plugins root="plugins" discovery="immediate-children" />
              <credits defaultLocale="en">
                <locale lang="en"><title>Test set</title><text>Synthetic test content.</text></locale>
                <locale lang="ja"><title>テスト</title><text>テスト</text></locale>
              </credits>
              <notice path="NOTICE.txt" />
            </plugin-set>
            """);
        File.WriteAllBytes(Path.Combine(plugin, "sheet.png"), PluginLoaderTests.CreateRgb8Png(128, 128));
        File.WriteAllText(Path.Combine(plugin, "plugin.xml"), $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <plug-in>
              <title>Road accessories</title>
              <author>Test Author</author>
              <contribution type="picture" id="{TEST-PICTURE}"><picture src="sheet.png" /></contribution>
              <contribution type="roadAccessory" id="{{BusStop}}">
                <name>Bus stop</name>
                <sprite><picture ref="{TEST-PICTURE}" /></sprite>
              </contribution>
              <contribution type="roadAccessory" id="{{Torii}}">
                <name>Torii</name>
                <sprite><picture ref="{TEST-PICTURE}" /></sprite>
                <category byid="8101" />
              </contribution>
              <contribution type="DummyCar" id="{{Car}}">
                <name>Van</name>
                <sprite origin="0,0" offset="8">
                  <picture ref="{TEST-PICTURE}" />
                  <variations><colorVariation /></variations>
                </sprite>
                <category byid="81" />
              </contribution>
            </plug-in>
            """);
        PackDirectory = PluginPackCompiler.PrepareSet(set, Path.Combine(root, "cache"), Path.Combine(RepoRoot(), "content/core"),
            referencePacks: [PreparedContentCatalog.BundledPack]).CacheDirectory;
        Registry = OptionalPluginRegistry.Load([PackDirectory]);
    }

    public void Dispose() { try { Directory.Delete(root, true); } catch { } }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }
}

public sealed class RoadAccessoryConstructionTests(RoadAccessorySet set) : IClassFixture<RoadAccessorySet>
{
    private const string BusStop = RoadAccessorySet.BusStop, Torii = RoadAccessorySet.Torii;
    private static readonly Location Start = new(14, 12, 2);
    private static GameTime Now => new(1980);
    private RailwayProfile Profile => set.Profile;

    private MixedSessionState Empty()
    {
        var t = new TerrainWorld(Profile.Terrain, "Accessories", new(40, 32, 16), 0, Enumerable.Repeat(new TerrainCell(2), 40 * 32), new(1, []), []);
        var world = new MixedWorld(Profile, t, new(1, []), [], [], city: CityGraph.Empty(Profile.City!, t.Space));
        return new(new(world), TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id, t.Name, new(40, 32, 16), 0)),
            clock: new(1980, 0, []), random: new RandomStreams(7).Capture());
    }

    private MixedConstructionState Road(MixedConstructionState s, Location from, Location to)
    {
        var plan = RoadConstruction.Preview(s, from, to, Profile.City!.Roads[0].Reference, false, Now);
        Assert.True(plan.Legal, plan.Reason);
        return RoadConstruction.Apply(s, plan);
    }

    private static MixedConstructionState Place(MixedConstructionState s, Location p, string type = BusStop)
    {
        var plan = RoadAccessoryConstruction.Preview(s.World, p, type);
        Assert.True(plan.Legal, plan.Reason);
        Assert.Empty(plan.Booking.Charges);
        return RoadAccessoryConstruction.Apply(s, plan, Now);
    }

    private static AccessoryComponent At(MixedConstructionState s, Location p) => s.World.At(p)!.Traffic!.Accessory!;

    [Fact]
    public void A_pack_binds_its_road_accessories_for_the_server_the_browser_and_the_catalog()
    {
        Assert.DoesNotContain(RailwayProfiles.Bundled.Bindings, b => b.Handler == RailwayHandler.RoadAccessory);
        var bound = Profile.Bindings.Where(b => b.Handler == RailwayHandler.RoadAccessory).Select(b => b.Reference).ToArray();
        Assert.Equal([BusStop, Torii], bound.Select(r => r.ContributionId));
        Assert.Equal(["roadAccessory", "DummyCar"], Profile.City!.RoadExtensions.Select(e => e.SourceType));
        Assert.Equal(bound, Profile.City.RoadExtensions[0].Definitions);
        Assert.Equal(RoadAccessorySet.Car, Profile.City.RoadExtensions[1].Definitions[^1].ContributionId);
        // A catalog entry without its state binding fails closed.
        Assert.Throws<ArgumentException>(() => new RailwayProfile(Profile.Terrain,
            Profile.Bindings.Where(b => b.Reference != bound[0]), Profile.FleetProfile, Profile.Stations, Profile.City));

        var composed = JsonDocument.Parse(set.Registry.ComposedProfilesBytes!).RootElement;
        Assert.Equal([("Bus stop", BusStop), ("Torii", Torii)], composed.GetProperty("roadAccessories").EnumerateArray()
            .Select(a => (a.GetProperty("name").GetString()!, a.GetProperty("reference").GetProperty("contributionId").GetString()!)));
        Assert.Equal(2, composed.GetProperty("railwayProfile").GetProperty("bindings").EnumerateArray().Count(b => b.GetProperty("handler").GetString() == "roadaccessory"));
        Assert.Equal(2, composed.GetProperty("cityProfile").GetProperty("roadExtensions").EnumerateArray()
            .Single(e => e.GetProperty("sourceType").GetString() == "roadAccessory").GetProperty("definitions").GetArrayLength());

        // No source set files a road accessory: the catalog puts it beside the cars, unless it names a category.
        using var browse = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(set.PackDirectory, "browse.json")));
        string Category(string id) => browse.RootElement.GetProperty("contributions").EnumerateArray().Single(c => c.GetProperty("id").GetString() == id)
            .GetProperty("categories").EnumerateArray().Single().GetProperty("byid").GetString()!;
        Assert.Equal(("81", "8101"), (Category(BusStop), Category(Torii)));
    }

    [Fact]
    public void A_fragment_prepared_before_road_accessories_still_composes()
    {
        var fragment = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(Path.Combine(set.PackDirectory, "profiles.json")))!.AsObject();
        Assert.True(fragment.Remove("roadAccessories"));
        var bundled = File.ReadAllBytes(Path.Combine(PreparedContentCatalog.BundledPack.CacheDirectory, "profiles.json"));
        var composed = JsonDocument.Parse(ProfileComposition.Compose(bundled, [(RoadAccessorySet.Pack, "1.0.0", Encoding.UTF8.GetBytes(fragment.ToJsonString()))]));
        Assert.Equal(0, composed.RootElement.GetProperty("roadAccessories").GetArrayLength());
    }

    // RoadAccessoryContribution.create: sprite 1 for a road with a north edge, with the dead-end adaptation of cars.
    [Theory]
    [InlineData(1, 1)] [InlineData(16, 1)] [InlineData(17, 1)] [InlineData(4, 0)] [InlineData(64, 0)] [InlineData(68, 0)]
    [InlineData(1 | 4 | 64, 1)] [InlineData(4 | 16 | 64, 0)] [InlineData(85, 1)] [InlineData(1 | 4, 1)] [InlineData(16 | 4, 0)]
    public void Axis_follows_the_source_north_bit_except_for_straight_roads_and_dead_ends(int edges, int axis) =>
        Assert.Equal(axis, RoadAccessoryConstruction.Axis(edges));

    [Fact]
    public void Accessories_stand_on_roads_for_free_and_replace_only_accessories()
    {
        var empty = Empty().Construction;
        Assert.Equal("roadAccessoryTarget", RoadAccessoryConstruction.Preview(empty.World, Start, BusStop).Reason);
        var road = Road(empty, Start, Start with { X = 17 });
        var p = Start with { X = 15 };
        var placed = Place(road, p);
        Assert.Equal((BusStop, 0, 0), (At(placed, p).Definition.ContributionId, At(placed, p).Direction, At(placed, p).Color));
        Assert.Equal(road.Accounts, placed.Accounts);
        var replace = RoadAccessoryConstruction.Preview(placed.World, p, Torii);
        Assert.True(replace.Legal, replace.Reason);
        Assert.Equal(At(placed, p), Assert.Single(replace.ComponentLosses).Accessory);
        Assert.Equal(Torii, At(RoadAccessoryConstruction.Apply(placed, replace, Now), p).Definition.ContributionId);
        var south = Road(empty, Start, Start with { Y = 15 });
        Assert.Equal(1, At(Place(south, Start with { Y = 13 }), Start with { Y = 13 }).Direction);

        Assert.Equal("invalidInput", RoadAccessoryConstruction.Preview(road.World, p, null).Reason);
        Assert.Equal("invalidInput", RoadAccessoryConstruction.Preview(road.World, p, BusStop, true).Reason);
        Assert.Equal("unavailableRoadBinding", RoadAccessoryConstruction.Preview(road.World, p, RoadAccessorySet.Car).Reason);
        Assert.Equal("outside", RoadAccessoryConstruction.Preview(road.World, new(-500, 0, 0), BusStop).Reason);

        // A car and an accessory share one slot, and neither displaces nor removes the other.
        Assert.Equal("accessoryOccupied", DummyCarConstruction.Preview(placed.World, p, RoadAccessorySet.Car, 0).Reason);
        Assert.Equal("carNotFound", DummyCarConstruction.Preview(placed.World, p, null, null, true).Reason);
        var parked = DummyCarConstruction.Apply(road, DummyCarConstruction.Preview(road.World, p, RoadAccessorySet.Car, 0), Now);
        Assert.Equal("accessoryOccupied", RoadAccessoryConstruction.Preview(parked.World, p, BusStop).Reason);
        Assert.Equal("roadAccessoryNotFound", RoadAccessoryConstruction.Preview(parked.World, p, null, true).Reason);

        var removal = RoadAccessoryConstruction.Preview(placed.World, p, null, true);
        Assert.True(removal.Legal, removal.Reason);
        Assert.Single(removal.ComponentLosses);
        Assert.Equal(road.World.At(p)!.Traffic, RoadAccessoryConstruction.Apply(placed, removal, Now).World.At(p)!.Traffic);
        Assert.Equal("roadAccessoryNotFound", RoadAccessoryConstruction.Preview(road.World, p, null, true).Reason);
    }

    [Fact]
    public void A_crossing_and_an_accessory_exclude_each_other_and_a_removed_road_takes_its_accessory()
    {
        var p = Start with { X = 15 };
        var end = Start with { X = 17 };
        var road = Road(Empty().Construction, Start, end);
        RailwayConstructionPlan Across(MixedConstructionState s) =>
            NormalRailwayConstruction.PreviewBuild(s.World, p.Move(Heading.North).Move(Heading.North), p.Move(Heading.South).Move(Heading.South));
        var crossed = NormalRailwayConstruction.Apply(road, Across(road), Now);
        Assert.Equal("accessoryOccupied", RoadAccessoryConstruction.Preview(crossed.World, p, BusStop).Reason);
        Assert.Equal("roadAccessoryNotFound", RoadAccessoryConstruction.Preview(crossed.World, p, null, true).Reason);

        var placed = Place(road, p);
        Assert.Equal("roadAccessoryCrossing", Across(placed).Reason);
        // Track along the road makes no crossing, so it may share the accessory's voxel.
        var along = NormalRailwayConstruction.PreviewBuild(placed.World, Start, end);
        Assert.True(along.Legal, along.Reason);
        var tracked = NormalRailwayConstruction.Apply(placed, along, Now);
        Assert.Equal(BusStop, At(tracked, p).Definition.ContributionId);
        Assert.Equal("roadAccessoryCrossing", RoadConstruction.Preview(tracked, p.Move(Heading.North), p.Move(Heading.South), Profile.City!.Roads[0].Reference, false, Now).Reason);

        var removal = RoadConstruction.Preview(placed, Start, end, null, true, Now);
        Assert.True(removal.Legal, removal.Reason);
        Assert.Contains(removal.Losses, l => l.Kind == "accessory" && l.Position == p);
        Assert.Null(RoadConstruction.Apply(placed, removal).World.At(p));
    }

    [Fact]
    public void An_accessory_survives_a_save_without_a_colour_and_an_invalid_one_is_refused()
    {
        TerrainProfile? Terrain(string r, string c, IEnumerable<TerrainPack> packs) => Profile.Terrain.Covers(r, c, packs) ? Profile.Terrain : null;
        RailwayProfile? Railway(string r, string c, IEnumerable<TerrainPack> packs) =>
            r == RailwayProfile.Ruleset && c == RailwayProfile.ContentVersion && Profile.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, packs) ? Profile : null;
        var p = Start with { X = 15 };
        var session = Empty();
        session = session.Successor(session.Revision, Road(session.Construction, Start, Start with { X = 17 }), session.ConstructionMode);
        session = session.Successor(session.Revision, Place(session.Construction, p, Torii), session.ConstructionMode);
        var bytes = SaveCodec.Write(session);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.DoesNotContain("\"color\":", text);
        var restored = SaveCodec.ReadWorld(bytes, Terrain, Railway).Mixed!;
        Assert.Equal(session.World.At(p)!.Traffic, restored.World.At(p)!.Traffic);
        Assert.Equal(bytes, SaveCodec.Write(restored));
        const string direction = "\"recipeId\":\"{TEST-TORII}\"},\"direction\":0";
        Assert.Contains(direction, text);
        foreach (var invalid in new[] { "2", "0,\"color\":0" })
            Assert.ThrowsAny<Exception>(() => SaveCodec.ReadWorld(Encoding.UTF8.GetBytes(text.Replace(direction, direction[..^1] + invalid)), Terrain, Railway));
    }
}
