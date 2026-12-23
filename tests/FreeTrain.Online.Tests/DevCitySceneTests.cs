using System.Collections.Immutable;
using FreeTrain.Online.Content;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// The developer worlds (DevCityScene): a connected one-way railway whose trains
// keep running and stop at every station, and a city mix that a large catalog of
// player-only parts cannot crowd out.
public sealed class DevCitySceneTests
{
    [Theory]
    [InlineData("small", 4, 2, 0, 4, 8)]
    [InlineData("medium", 6, 3, 0, 8, 12)]
    [InlineData("large", 10, 5, 2, 8, 32)]
    public void Network_is_connected_through_branch_junctions_with_platforms_as_long_as_the_trains(string mode, int stops, int branches,
        int branchStops, int length, int trains)
    {
        var network = DevRailNetwork.Build(mode);
        var w = network.Session.World;
        Assert.Equal(length, network.TrainLength);
        Assert.Equal(branches, network.Branches.Count);
        int stations = stops + branches * (1 + branchStops);
        Assert.Equal(stations, network.StationCells.Count);
        Assert.Equal(stations, w.Stations!.Buildings.Length);
        // A platform on each main-line track at every stop, one at each branch stop.
        Assert.Equal(2 * stops + branches * (1 + branchStops), w.Stations.Platforms.Length);
        Assert.All(w.Stations.Platforms, p => { Assert.NotNull(p.HostId); Assert.True(p.Length >= length); });
        var junctions = w.Voxels.Where(v => v.Traffic?.Rail is {} r && w.Profile.Resolve(r.Definition).Handler == RailwayHandler.Junction)
            .Select(v => v.Position).ToHashSet();
        Assert.Equal(network.Branches.SelectMany(b => new[] { b.Diverge, b.Merge }).ToHashSet(), junctions);
        Assert.DoesNotContain(w.Voxels, v => v.Traffic?.Rail != null && w.Terrain.IsTrainBorder(v.Position));
        // Station buildings of several kinds, each clear of the track by a cell.
        var definitions = w.Profile.Stations!.Definitions.ToDictionary(d => d.Reference);
        Assert.True(w.Stations.Buildings.Select(b => definitions[b.Definition].Name).Distinct().Count() >= Math.Min(4, stations));
        foreach (var b in w.Stations.Buildings)
        {
            var d = definitions[b.Definition];
            for (int x = -1; x <= d.SizeX; x++) for (int y = -1; y <= d.SizeY; y++)
                Assert.Null(w.At(new(b.Location.X + x, b.Location.Y + y, b.Location.Z))?.Traffic);
        }

        var fleet = network.Session.Fleet!;
        Assert.Equal(trains, network.Trains);
        Assert.Equal(trains, fleet.Trains.Length);
        Assert.All(fleet.Trains, t => { Assert.Equal(length, t.Cars.Length); Assert.NotEqual(TrainOperationalState.Unplaced, t.State); });
        var branchControllers = network.Branches.Select(b => b.ControllerId).ToHashSet();
        Assert.Equal(network.MainTrains, fleet.Trains.Count(t => fleet.EffectiveController(t.Id).Kind == FleetControllerKind.Simple));
        Assert.All(fleet.Trains, t => Assert.True(fleet.EffectiveController(t.Id).Kind == FleetControllerKind.Simple || branchControllers.Contains(t.ControllerId!.Value)));
        foreach (var b in network.Branches)
        {
            var controller = fleet.Controllers.Single(c => c.Id == b.ControllerId);
            Assert.Equal(FleetControllerKind.Timetable, controller.Kind);
            Assert.Equal([new FleetJunctionSetting(b.Diverge, FleetJunctionRoute.Curve)], controller.Junctions.ToArray());
            Assert.True(fleet.Trains.Count(t => t.ControllerId == b.ControllerId) > 0);
        }
    }

    [Theory]
    [InlineData("small")]
    [InlineData("large")]
    public void Trains_keep_running_and_stop_at_every_station_on_their_line(string mode)
    {
        var network = DevRailNetwork.Build(mode);
        var s = network.Session;
        var hosts = s.World.Stations!.Platforms.SelectMany(p => p.Yards.Select(y => (y.Location, Host: p.HostId!.Value)))
            .ToDictionary(x => x.Location, x => x.Host);
        var at = s.World.Stations.Buildings.ToDictionary(b => b.Location, b => b.Id);
        var own = network.Branches.ToDictionary(b => b.ControllerId, b => b.Stations.Select(c => at[c]).ToHashSet());
        var main = at.Values.Except(own.Values.SelectMany(x => x)).ToHashSet();
        var visited = s.Fleet!.Trains.ToDictionary(t => t.Id, _ => new HashSet<long>());
        var moved = s.Fleet.Trains.ToDictionary(t => t.Id, _ => 0L);
        const long minutes = 48 * 60;
        for (long m = 1; m <= minutes; m++)
        {
            s.AdvanceOneMinute();
            foreach (var t in s.Fleet!.Trains)
            {
                if (t.State == TrainOperationalState.Moving) moved[t.Id] = m;
                if (t.State == TrainOperationalState.StoppingAtStation && t.Head.State is FleetCarState.Inside head &&
                    hosts.TryGetValue(head.Location, out var station)) visited[t.Id].Add(station);
            }
        }
        foreach (var t in s.Fleet!.Trains)
        {
            // No train is held for longer than a station stop and the queue behind it.
            Assert.True(minutes - moved[t.Id] < 120, $"Train {t.Id} last moved at minute {moved[t.Id]}.");
            var line = t.ControllerId is {} c && own.TryGetValue(c, out var branch) ? main.Concat(branch).ToHashSet() : main;
            Assert.Equal(line, visited[t.Id]);
        }
    }

    [Fact]
    public void Countryside_puts_farm_hot_spots_on_the_lower_half_of_the_map()
    {
        var scene = DevCityScene.BuildUnfinished("small");
        var w = scene.Session.World; var city = w.City!;
        var covers = city.State.Ground.Select(g => (g.Location, city.Profile.GroundDefinition(g.Definition).Handler)).ToArray();
        // The capacity land phase adds only farmland, so rice fields and greenhouses are the hot spots'.
        var farms = covers.Where(c => c.Handler is "rice" or "vinyl").ToArray();
        Assert.Contains(farms, c => c.Handler == "rice");
        Assert.Contains(farms, c => c.Handler == "vinyl");
        Assert.All(farms, c => Assert.True(w.Terrain.Space.ToStorage(c.Location).V >= w.Terrain.Space.VerticalSize / 2));
        Assert.True(covers.Length > 4 * 9 + farms.Length, "No farmland hot spot.");
    }

    [Fact]
    public void Mix_takes_varied_computer_buildable_buildings_from_a_catalog_of_player_only_parts()
    {
        // The AdditionalPluginSet shape: thousands of player-only one-cell parts
        // (sloped roads) declared ahead of the buildings, and one buildable family
        // with hundreds of variants.
        var bundled = RailwayProfiles.Bundled.City!;
        var pack = bundled.Structures[0].Reference.PackId;
        var shop = bundled.Structures.First(d => d.Population?.Kind == "ShopperPopulation").Population;
        DefinitionReference Ref(string id) => new(pack, "{dev-mix-" + id + "}", "{dev-mix-" + id + "}");
        var roads = Enumerable.Range(0, 3000).Select(i => new CityStructureDefinition(Ref("road" + i), CityStructureKind.Fixed,
            "Sloped road", 1, 1, 1, 1, 100, null, ComputerCannotBuild: true)).ToArray();
        var parasols = Enumerable.Range(0, 600).Select(i => new CityStructureDefinition(Ref("parasol" + i), CityStructureKind.Fixed,
            "Parasols", 1, 1, 1, 1, 100, shop, ComputerCannotBuild: false)).ToArray();
        var added = roads.Concat(parasols).ToArray();
        var city = new CityProfile(bundled.Packs,
            bundled.Bindings.Concat(added.Select(d => new CityContentBinding(d.Reference, "commercial", "test", "fixed-3d", d.ComputerCannotBuild, false))),
            added.Concat(bundled.Structures), bundled.Roads, bundled.Ground, bundled.RoadExtensions);

        var plan = DevCityScene.Mix(city, CapacityCityScene.Seed);
        Assert.False(plan.EachOnce);
        var picks = plan.Order(0, () => 0).Take(200).ToArray();
        Assert.Equal(200, picks.Length);
        Assert.DoesNotContain(picks, d => d.ComputerCannotBuild);
        Assert.All(picks, d => Assert.True(d.MinimumHeight <= 4));
        Assert.True(picks.Count(d => d.Name == "Parasols") <= 10, "One large family dominates the mix.");
        var kinds = picks.GroupBy(d => d.Population?.Kind ?? "").ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal("ResidentialPopulation", kinds.MaxBy(k => k.Value).Key);
        Assert.True(kinds.Count >= 5);
        // Every buildable family, landmarks included, is in the first round of the city.
        Assert.Equal(plan.Placeable.Select(d => d.Name).ToHashSet(), picks.Select(d => d.Name).ToHashSet());
        // A landmark family (12 or more cells) is taken once per 1,000 structures.
        Assert.All(picks.Where(d => d.Area >= 12).GroupBy(d => d.Name), g => Assert.Single(g));
    }
}
