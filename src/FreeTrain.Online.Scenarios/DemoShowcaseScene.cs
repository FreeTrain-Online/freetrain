using System.Collections.Immutable;
using System.Security.Cryptography;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Scenarios;

/// <summary>
/// Hand-crafted composite showcase world for the login/demo backdrop, built strictly
/// from core bundled (<c>fto-bundled</c>) assets and production simulation operations.
/// Blends cues from all eight sample worlds (coastal bay bridge on piers, central hub
/// with steel girder viaduct, civic stadium/castle precinct, sculpted coastal ridges,
/// signalized urban street grid with parked cars, terraced waterfront seawall &amp; port,
/// hillside commuter suburbs, and countryside rice paddies, creeks, farms &amp; mixed forests).
/// Sized 128x256x16 so the entire curated camera panning tour never reveals a map edge.
/// </summary>
public static class DemoShowcaseScene
{
    public const int H = 128;
    public const int V = 256;
    public const int Z = 16;
    public const int WaterLevel = 4;
    public const int PlainZ = 5;
    public const int Seed = 202702;

    static readonly Heading N = Heading.North, E = Heading.East, S = Heading.South, W = Heading.West;

    // ---- Bundled asset contribution IDs (fto-bundled) ----------------------------
    const string RoadTwoLaneLights = "{8DB8AF0F-B615-4BC1-8160-9706FDF6FB6B}";
    const string RoadTwoLane = "{7254CD19-38B1-42DB-84E3-88F9A5C88E42}";
    const string RoadOneLane = "{FAF0E7F9-3BCA-49B4-9F80-D0216B2D136A}";

    const string StationTokyo = "{3DCA36FF-F475-44f8-A33F-4AD032BE3F69}";       // 9x2x2
    const string StationHakodate = "{3D64E31D-0579-4d37-920A-5A5201A8C984}";    // 1x2x2
    const string StationCityL = "{DFF22973-08DB-4064-8CD6-26BAB537C0F0}";       // 1x1x2
    const string StationLocal1L = "{E1C41DF8-6C9B-465d-A798-2624551AC4FD}";     // 1x1x1
    const string StationLocal2R = "{6F5B56E6-F21E-41ba-89FC-B037E5EB0BE7}";     // 1x1x1

    const string StockKomachi = "{F4D54B1E-534E-47b0-9EA7-76CE075423E4}";
    const string StockRaicho = "{3983B298-ADB1-4905-94E5-03B7AAE5A221}";
    const string StockFT1 = "{F3604C61-D0D5-4c9c-ADD6-405610FA6250}";
    const string StockFT2 = "{2C6F6C72-FA4B-4941-84C1-57553C8A5C2A}";
    const string StockFT3 = "{F7134C8E-6B63-4780-AF16-90D33131CD07}";

    const string StructStadium = "{0EB17496-838E-43c8-941F-896EAF9396AF}";         // 10x6x2
    const string StructOsakaCastle = "{12CA8CE9-7D92-44CA-BB96-47C4A60A8316}-0:0"; // 2x2x4
    const string StructPark = "{9DEDC549-A1A8-4a14-A7A5-D18F388BE975}-0:0";        // 2x2x1
    const string StructTemple = "{628C6F59-9B1A-48a8-8815-48AC0D15765E}-0:0";      // 2x2x1
    const string StructPortContainerEW = "{DBE8EACF-C94D-4e02-AA29-43AC34F96AC9}-0:1"; // 4x2x2
    const string StructPortContainerNS = "{DBE8EACF-C94D-4e02-AA29-43AC34F96AC9}-0:0"; // 2x4x2
    const string StructPortPier = "{B32B765C-C74C-4BD9-84C6-E75A3E6DFC27}-0:0";    // 1x1x1
    const string StructPortPassenger = "{E0F69A4B-A3EE-4605-8987-7E63737EA481}-0:0"; // 1x1x1
    const string StructWarehouse = "{32D21DEE-99A5-414F-BAF7-6BBD705A7485}-0:0";   // 1x1x1
    const string StructFactory = "{235CBE6F-7AD4-4334-8FFB-E54B2F0643A2}-0:0";     // 2x3x3
    const string StructSkyscraperGlass = "{D57200E0-8E73-4899-8EEC-0E9AC95C3D40}-0:0"; // 5x6x3..10
    const string StructSkyscraperTri = "{C35B9F7A-7D69-4D1B-9B92-D05CBF4C20D7}-0:0";   // 5x5x3..10
    const string StructOfficeHeliA = "{9BF4DD25-050A-4633-BC8B-0B8B226FC5E8}-0:0";     // 3x2x3..10
    const string StructOfficeHeliB = "{9BF4DD25-050A-4633-BC8B-0B8B226FC5E8}-0:1";     // 2x3x3..10
    const string StructOfficeA0 = "{442C7E12-A3BA-4c25-9129-C3803EA760BC}-0:0";        // 3x2x2..10
    const string StructOffice2x2 = "{9ECE312F-DB6A-415a-880A-E62FCE9AEB00}-0:0";       // 2x2x3..10
    const string StructMidRiseOffice = "{B99FA2F7-F138-46a1-99F7-34AE23A157F6}-0:0";   // 2x2x3
    const string StructMirror1x1 = "{AD825AF4-A4C9-438a-8F0C-B2DD581F2192}-0:0";       // 1x1x5
    const string StructDeptStore = "{2C3ED0DA-FBA1-4586-9691-67DC93B851C9}-0:0";       // 2x2x3
    const string StructElectronics = "{D6DED1EF-FA6F-4734-A4CA-46D217A1EC1F}-0:0";     // 2x2x2
    const string StructParking = "{72AF542C-3251-43ad-9094-43E6FDDE9420}-0:0";         // 2x2x2..10
    const string StructOffice1x1 = "{4A00A798-AC00-437e-A888-D89BA53AE521}-0:0";       // 1x1x2..10
    const string StructMixed1x1 = "{1F81CA6C-4D44-418B-A242-A9E4104648D3}";            // 1x1x2..3
    const string StructConvenience = "{487900B6-EBCA-4c98-9E28-194050E9706D}-0:0";     // 1x1x1
    const string StructResConvenience = "{BC43CE38-601A-42c7-992A-6049CCD29B94}-0:0";  // 1x1x1
    const string StructBeefBowl = "{DD1224B9-2F1A-4c25-9E65-4E604F3342C7}-0:0";        // 1x1x2
    const string StructBurger = "{594D6A74-2678-4a35-9FE6-E2FFA90C207A}-0:0";          // 1x1x1
    const string StructBento = "{B83A15E9-9284-4569-A1BF-266DF9B1560A}-0:0";           // 1x1x1
    const string StructCondo3x2 = "{712E0D9A-1A79-4fd5-A1A5-B08B3336F047}-0:0";        // 3x2x2..8
    const string StructCondo2x2Var = "{985CAC71-11BD-44b7-917E-D6D455CE0143}-0:0";     // 2x2x3..10
    const string StructCondo2x2Fix = "{9F3E82AD-2A49-4aef-954C-E872F535B3D8}-0:0";     // 2x2x3
    const string StructCondo1x3 = "{551BB418-4604-4fca-88AC-5F71068FE04A}-0:0";        // 1x3x4
    const string StructApt4x2 = "{8CE18936-7C28-4a91-8B40-9CCED1F48968}-0:0";          // 4x2x3
    const string StructApt1x1 = "{C7536844-7CD0-49e0-8982-2819F5792B32}-0:0";          // 1x1x2..5
    const string StructTractHouse = "{27D6D0C0-2B1A-4494-9257-14C208168075}-0:0";      // 1x1x1
    const string StructDetached = "{3D8FA264-BE4A-4a4f-97E6-950779C89599}-0:0";        // 1x1x1
    const string StructPrivateSmall = "{DD8340A1-BD1A-4E2E-B42D-F162D6D6CE65}-0:0";    // 1x1x1
    const string StructSmallHouse = "{D6DE0AED-AECF-4d7f-8455-488016997FFF}-0:0";      // 1x1x1
    const string StructFarmhouse2x2 = "{7775E0B1-AF3E-46A4-A0E6-06AF87989A7E}-0:0";    // 2x2x1
    const string StructFarmhouse2x1 = "{95F5EF63-1B4D-4EE3-8BF3-4BD5B7AC5311}-0:0";    // 2x1x2
    const string StructFarmhouse1x2 = "{95F5EF63-1B4D-4EE3-8BF3-4BD5B7AC5311}-0:1";    // 1x2x2

    const string CreekId = "{25AA2C3E-2014-4134-A4FB-DAD90FDBC758}";
    const string FenceHedge = "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-4";
    const string FenceShrubs = "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-8";
    const string FenceWallRail = "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-3";
    const string FenceWhite = "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-1a";
    const string FenceBrick = "{3C004934-9F91-46C1-C477-CA3AD090FC3A}-7";

    static readonly string[] ForestIds =
    [
        "{FBD0CD06-016A-4037-AB15-02040218CBAA}", // Cedar
        "{4B732903-B207-4693-9CF7-19AED4E42604}", // Pine
        "{CE18E96E-336B-4C8A-80E6-F149DAEFD6E4}", // Camphor
        "{88868086-3B45-46B5-A3F1-8D0E735DBD1C}", // Maple
        "{77961EC1-0406-42C7-A5F5-ADEC3555400E}", // Ginkgo
        "{DF43FB52-E197-451D-B4A3-1114BBFF69D9}", // Beech
    ];
    const string ForestBamboo = "{25656A24-5E4F-46B5-C477-ECC58BDF8F6F}";

    static readonly string[] RoadCarIds =
    [
        "{A0DBA150-FC4E-5E1D-861C-2D0C47CB0DBC}", // Sedan R
        "{1A428342-CD44-58E5-B589-6746C7BB3B60}", // Sedan L
        "{BB815780-81F5-560C-B69D-A106683BE098}", // Kei R
        "{F3761CC5-7387-598E-9AC8-EEC98337FBC1}", // Kei L
        "{A7A8B907-607C-5261-A3AA-2E27094E5994}", // Wagon R
        "{D1F80AC6-C15F-5294-8BEB-6CD420DF82B8}", // Wagon L
    ];

    public static MixedSessionState Build(CancellationToken cancel = default)
    {
        var space = new WorldSpace(H, V, Z);
        var rng = new Random(Seed);

        // =========================================================================
        // 1. COMPOSITE TERRAIN HEIGHTMAP + WATERFRONT SEAWALL TERRACES
        // =========================================================================
        var terrain = BuildTerrain(space, cancel);
        terrain = ApplyWaterfrontTerraces(terrain, space);

        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Bay & Valley Showcase", new(H, V, Z), WaterLevel);
        var state = new MixedConstructionState(MixedWorld.FromTerrain(RailwayProfiles.Bundled, terrain), new());

        void Rail(Location from, Location to)
        {
            cancel.ThrowIfCancellationRequested();
            var plan = NormalRailwayConstruction.PreviewBuild(state.World, from, to);
            if (!plan.Legal) throw new InvalidOperationException($"Showcase rail {from}->{to}: {plan.Reason}");
            state = NormalRailwayConstruction.Apply(state, plan, new(0));
        }

        void Bridge(Location from, Location to)
        {
            cancel.ThrowIfCancellationRequested();
            var plan = BridgeRailwayConstruction.Preview(state.World, from, to);
            if (!plan.Legal) throw new InvalidOperationException($"Showcase bridge {from}->{to}: {plan.Reason}");
            state = BridgeRailwayConstruction.Apply(state, plan, new(0));
        }

        void Girder(Location from, Location to)
        {
            cancel.ThrowIfCancellationRequested();
            var plan = GirderRailwayConstruction.Preview(state.World, from, to);
            if (!plan.Legal) throw new InvalidOperationException($"Showcase girder {from}->{to}: {plan.Reason}");
            state = GirderRailwayConstruction.Apply(state, plan, new(0));
        }

        void Slope(Location @base, Heading climb)
        {
            cancel.ThrowIfCancellationRequested();
            var plan = SlopeRailwayConstruction.PreviewBuild(state.World, @base, climb);
            if (!plan.Legal) throw new InvalidOperationException($"Showcase slope {@base} {climb}: {plan.Reason}");
            state = SlopeRailwayConstruction.Apply(state, plan, new(0));
        }

        void Polyline(IReadOnlyList<Location> vertices)
        {
            for (int i = 1; i < vertices.Count; i++) Rail(vertices[i - 1], vertices[i]);
        }

        // =========================================================================
        // 2. RAILWAY NETWORK:
        //    Line A (Double-Track Express: Outer CW + Inner CCW)
        //      - Central Hub (Y=118/120), East Waterfront (X=142/144),
        //      - Coastal Bay Pier Bridge (Y=146/148 over open sea),
        //      - West Elevated Steel Girder Viaduct (X=98/100, Z=5->6->5).
        //    Line B (Single-Track Countryside & Hillside Local Loop)
        //      - Central Local (Y=112), Hillside Suburbs (Y=98),
        //      - Countryside Valley (X=150 & X=166 through rice paddies & creeks).
        // =========================================================================

        // --- Line A Outer (Clockwise): [98..144] x [118..148], bevel 6 ---
        Polyline([
            new(98, 124, PlainZ), new(104, 118, PlainZ), new(138, 118, PlainZ),
            new(144, 124, PlainZ), new(144, 142, PlainZ), new(138, 148, PlainZ), new(134, 148, PlainZ)
        ]);
        Bridge(new(134, 148, PlainZ), new(108, 148, PlainZ));
        Polyline([new(108, 148, PlainZ), new(104, 148, PlainZ), new(98, 142, PlainZ)]);
        Slope(new(98, 141, PlainZ), N);
        Girder(new(98, 137, PlainZ + 1), new(98, 129, PlainZ + 1));
        Slope(new(98, 125, PlainZ), S);
        Rail(new(98, 142, PlainZ), new(98, 141, PlainZ));
        Rail(new(98, 125, PlainZ), new(98, 124, PlainZ));
        Rail(new(98, 138, PlainZ + 1), new(98, 137, PlainZ + 1));
        Rail(new(98, 129, PlainZ + 1), new(98, 128, PlainZ + 1));

        // --- Line A Inner (Counter-Clockwise): [100..142] x [120..146], bevel 4 ---
        Polyline([
            new(100, 124, PlainZ), new(104, 120, PlainZ), new(138, 120, PlainZ),
            new(142, 124, PlainZ), new(142, 142, PlainZ), new(138, 146, PlainZ), new(134, 146, PlainZ)
        ]);
        Bridge(new(134, 146, PlainZ), new(108, 146, PlainZ));
        Polyline([new(108, 146, PlainZ), new(104, 146, PlainZ), new(100, 142, PlainZ)]);
        Slope(new(100, 141, PlainZ), N);
        Girder(new(100, 137, PlainZ + 1), new(100, 129, PlainZ + 1));
        Slope(new(100, 125, PlainZ), S);
        Rail(new(100, 142, PlainZ), new(100, 141, PlainZ));
        Rail(new(100, 125, PlainZ), new(100, 124, PlainZ));
        Rail(new(100, 138, PlainZ + 1), new(100, 137, PlainZ + 1));
        Rail(new(100, 129, PlainZ + 1), new(100, 128, PlainZ + 1));

        // --- Line B (Countryside Valley & Hillside Local Loop, Clockwise, Z = 5) ---
        Polyline([
            new(116, 98, PlainZ), new(158, 98, PlainZ), new(166, 106, PlainZ),
            new(166, 146, PlainZ), new(162, 150, PlainZ), new(154, 150, PlainZ),
            new(150, 146, PlainZ), new(150, 116, PlainZ), new(146, 112, PlainZ),
            new(116, 112, PlainZ), new(112, 108, PlainZ), new(112, 102, PlainZ),
            new(116, 98, PlainZ),
        ]);

        // --- Electric poles & Three-aspect signals ---
        void TryPole(Location p, string type)
        {
            var plan = PoleRailwayConstruction.Preview(state.World, p, type);
            if (plan.Legal) state = PoleRailwayConstruction.Apply(state, plan, new(0));
        }

        void TrySignal(Location p, int dir)
        {
            var plan = SignalRailwayConstruction.Preview(state.World, p, SignalRailwayConstruction.ThreeAspect, dir);
            if (plan.Legal) state = SignalRailwayConstruction.Apply(state, plan, new(0));
        }

        for (int x = 106; x <= 136; x += 4)
        {
            if (x is >= 123 and <= 132) continue;
            TryPole(new(x, 118, PlainZ), PoleRailwayConstruction.Double1);
            TryPole(new(x, 120, PlainZ), PoleRailwayConstruction.Double2);
        }
        for (int x = 120; x <= 154; x += 5)
        {
            if (x is >= 126 and <= 134) continue;
            TryPole(new(x, 98, PlainZ), PoleRailwayConstruction.Single1);
        }
        for (int y = 118; y <= 144; y += 6)
            TryPole(new(150, y, PlainZ), PoleRailwayConstruction.Single2);

        TrySignal(new(121, 118, PlainZ), E.Index);
        TrySignal(new(134, 120, PlainZ), W.Index);
        TrySignal(new(136, 148, PlainZ), W.Index);
        TrySignal(new(106, 146, PlainZ), E.Index);
        TrySignal(new(144, 127, PlainZ), S.Index);
        TrySignal(new(142, 138, PlainZ), N.Index);
        TrySignal(new(122, 112, PlainZ), W.Index);
        TrySignal(new(125, 98, PlainZ), E.Index);
        TrySignal(new(166, 123, PlainZ), S.Index);

        if (state.World.Voxels.Any(x => x.Traffic?.Rail != null && state.World.Terrain.IsTrainBorder(x.Position)))
            throw new InvalidOperationException("Showcase railway reaches the train border.");

        // Reopen strictly under bundled profiles, enable fleet + city (growth OFF)
        var built = new MixedSessionState(state, TerrainProvenance.From(request), revision: state.World.Revision);
        var opened = SaveCodec.ReadWorld(SaveCodec.Write(built),
            (r, c, p) => TerrainProfiles.Bundled.Covers(r, c, p) ? TerrainProfiles.Bundled : null,
            (r, c, p) => RailwayProfiles.Bundled.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, p) ? RailwayProfiles.Bundled : null).Mixed!;
        var world = opened.World.EnableFleet(opened.World.Profile.FleetProfile!);
        var s = new MixedSessionState(new(world, opened.Construction.Accounts), opened.Provenance,
            clock: new(CapacityCityScene.BuildMinute, 0, []), random: new RandomStreams(Seed).Capture(), revision: world.Revision);
        s = CityHeat.Enable(s);
        s = CitySettings.Apply(s, CitySettingsCandidate.From(s.World.City!.State.Settings),
            CitySettingsCandidate.From(new()) with { GrowthEnabled = false, CityRoads = false, LandPriceScale = 2.0 });

        var stationCatalog = s.World.Profile.Stations!.Definitions.ToDictionary(d => d.Reference.ContributionId, d => d, StringComparer.Ordinal);
        var city = s.World.City!.Profile;
        var structCatalog = city.Structures.ToDictionary(d => d.Reference.ContributionId, d => d, StringComparer.Ordinal);
        var groundCatalog = city.Ground.ToDictionary(d => d.Reference.ContributionId, d => d, StringComparer.Ordinal);
        var roadCatalog = city.Roads.ToDictionary(d => d.Reference.ContributionId, d => d, StringComparer.Ordinal);

        CityCandidate Cand() => new(s.Construction, s.Clock.Capture(), s.Random.Capture());

        // =========================================================================
        // 3. STATIONS & PLATFORMS
        // =========================================================================
        void PlaceStation(Location loc, string stationId)
        {
            var def = stationCatalog[stationId];
            var plan = StationBuildingConstruction.Preview(s.World, loc, def.Reference);
            if (!plan.Legal) throw new InvalidOperationException($"Station {stationId} at {loc}: {plan.Reason}");
            s = StationBuildingConstruction.Commit(s, plan);
        }

        PlaceStation(new(123, 115, PlainZ), StationTokyo);
        {
            var plan = WidePlatformConstruction.Preview(s.World, new(125, 119, PlainZ), E, 6, secondLane: true);
            if (!plan.Legal) throw new InvalidOperationException($"Central wide platform: {plan.Reason}");
            s = WidePlatformConstruction.Commit(s, plan);
        }

        PlaceStation(new(146, 132, PlainZ), StationHakodate);
        {
            var plan = WidePlatformConstruction.Preview(s.World, new(143, 130, PlainZ), S, 6, secondLane: true);
            if (!plan.Legal) throw new InvalidOperationException($"East waterfront wide platform: {plan.Reason}");
            s = WidePlatformConstruction.Commit(s, plan);
        }

        PlaceStation(new(127, 110, PlainZ), StationCityL);
        {
            var plan = ThinPlatformConstruction.Preview(s.World, new(126, 112, PlainZ), E, 5, roof: true);
            if (!plan.Legal) throw new InvalidOperationException($"Central local platform: {plan.Reason}");
            s = ThinPlatformConstruction.Commit(s, plan);
        }

        PlaceStation(new(129, 96, PlainZ), StationLocal2R);
        {
            var plan = ThinPlatformConstruction.Preview(s.World, new(128, 98, PlainZ), E, 5, roof: true);
            if (!plan.Legal) throw new InvalidOperationException($"Hillside platform: {plan.Reason}");
            s = ThinPlatformConstruction.Commit(s, plan);
        }

        PlaceStation(new(168, 128, PlainZ), StationLocal1L);
        {
            var plan = ThinPlatformConstruction.Preview(s.World, new(166, 126, PlainZ), S, 5, roof: false);
            if (!plan.Legal) throw new InvalidOperationException($"Countryside platform: {plan.Reason}");
            s = ThinPlatformConstruction.Commit(s, plan);
        }

        // =========================================================================
        // 4. FLEET: 5 BUNDLED TRAINS — MATCHED SPEED RATINGS PER TRACK LOOP
        //    Line A Outer (CW,  minutes=2): Raicho (4c) + FT1 Series (3c)
        //    Line A Inner (CCW, minutes=1): Komachi (4c, dedicated express loop)
        //    Line B Local (CW,  minutes=3): FT2 Series (3c) + FT2 Series (2c)
        // =========================================================================
        var stocks = RollingStockCatalog.Bundled.Trains.ToDictionary(t => t.Binding.ContributionId, t => t, StringComparer.Ordinal);
        (string StockId, int Length, Location[] Cells, Heading Travel)[] deployments =
        [
            // Line A Outer (CW): both trains rated 2 min/voxel, spaced half a loop apart
            (StockRaicho,  4, [new(112, 118, PlainZ), new(113, 118, PlainZ), new(114, 118, PlainZ), new(115, 118, PlainZ)], E),
            (StockFT1,     3, [new(144, 138, PlainZ), new(144, 139, PlainZ), new(144, 140, PlainZ)], S),
            // Line A Inner (CCW): solo Komachi rated 1 min/voxel on its own dedicated track
            (StockKomachi, 4, [new(112, 146, PlainZ), new(113, 146, PlainZ), new(114, 146, PlainZ), new(115, 146, PlainZ)], E),
            // Line B Local (CW): both trains rated 3 min/voxel, spaced half a loop apart
            (StockFT2,     3, [new(140, 98, PlainZ), new(141, 98, PlainZ), new(142, 98, PlainZ)], E),
            (StockFT2,     2, [new(150, 134, PlainZ), new(150, 133, PlainZ)], N),
        ];

        foreach (var (stockId, length, cells, travel) in deployments)
        {
            s = FleetTrading.Commit(s, FleetTrading.QuotePurchase(s, stocks[stockId].Binding, length, 1));
            var trainId = s.Fleet!.Trains[^1].Id;
            FleetDeploymentPlan? chosen = null;
            foreach (var tail in new[] { cells[0], cells[^1] })
            foreach (var reverse in new[] { false, true })
            {
                FleetDeploymentPlan plan;
                try { plan = FleetDeployment.PreviewPlacement(s, trainId, tail, reverse); }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException) { continue; }
                if (plan.Train.Head.State is FleetCarState.Inside head && head.Location == cells[^1] && head.Heading == travel &&
                    plan.Train.Cars.Select(c => ((FleetCarState.Inside)c.State).Location).ToHashSet().SetEquals(cells))
                {
                    chosen = plan;
                    break;
                }
            }
            if (chosen == null) throw new InvalidOperationException($"Could not deploy train {stockId} at {cells[0]}..{cells[^1]}.");
            s = FleetDeployment.Commit(s, chosen);
        }

        // =========================================================================
        // 5. COHESIVE ROAD NETWORK (NO STUBS, CLEAN CREEK CLEARANCE, PARKED CARS)
        // =========================================================================
        var roadLightsRef = roadCatalog[RoadTwoLaneLights].Reference;
        var roadTwoRef = roadCatalog[RoadTwoLane].Reference;
        var roadOneRef = roadCatalog[RoadOneLane].Reference;

        void TryRoad(Location from, Location to, DefinitionReference roadRef)
        {
            var plan = RoadConstruction.Preview(s.Construction, from, to, roadRef, false, s.Clock.Time);
            if (plan.Legal) s = s.Successor(s.Revision, RoadConstruction.Apply(s.Construction, plan), s.ConstructionMode);
        }

        // Station Boulevard (Civic Stadium -> Tokyo Station -> Countryside entry)
        TryRoad(new(96, 114, PlainZ), new(148, 114, PlainZ), roadLightsRef);
        // Downtown Mid & Waterfront Avenues (east of viaduct X=103..139, connected cleanly to N-S boulevards!)
        TryRoad(new(103, 130, PlainZ), new(139, 130, PlainZ), roadLightsRef);
        TryRoad(new(103, 135, PlainZ), new(139, 135, PlainZ), roadLightsRef);
        // Downtown North-South Boulevards
        TryRoad(new(103, 122, PlainZ), new(103, 135, PlainZ), roadLightsRef);
        TryRoad(new(112, 114, PlainZ), new(112, 135, PlainZ), roadLightsRef);
        TryRoad(new(121, 100, PlainZ), new(121, 135, PlainZ), roadLightsRef);
        TryRoad(new(132, 100, PlainZ), new(132, 135, PlainZ), roadLightsRef);
        TryRoad(new(139, 114, PlainZ), new(139, 135, PlainZ), roadLightsRef);
        // West Civic-to-Port Avenue running cleanly parallel beside the viaduct (no dead-end stubs!)
        TryRoad(new(96, 106, PlainZ), new(96, 122, PlainZ), roadTwoRef);
        TryRoad(new(94, 122, PlainZ), new(96, 122, PlainZ), roadTwoRef);
        TryRoad(new(94, 122, PlainZ), new(94, 150, PlainZ), roadTwoRef);
        TryRoad(new(94, 144, PlainZ), new(104, 144, PlainZ), roadTwoRef);
        // Civic Stadium & Osaka Castle Park perimeter (connects into N-S streets without hanging stubs)
        TryRoad(new(96, 106, PlainZ), new(121, 106, PlainZ), roadTwoRef);
        TryRoad(new(109, 100, PlainZ), new(109, 114, PlainZ), roadTwoRef);
        // Hillside Commuter Suburb streets (Z=5, Z=6, Z=7)
        TryRoad(new(106, 94, PlainZ), new(146, 94, PlainZ), roadTwoRef);
        TryRoad(new(106, 90, PlainZ), new(144, 90, PlainZ), roadOneRef);
        TryRoad(new(115, 90, PlainZ), new(115, 106, PlainZ), roadOneRef);
        TryRoad(new(126, 90, PlainZ), new(126, 96, PlainZ), roadOneRef);
        TryRoad(new(137, 90, PlainZ), new(137, 106, PlainZ), roadOneRef);
        // Hillside Z=6 terrace street
        TryRoad(new(108, 81, PlainZ + 1), new(140, 81, PlainZ + 1), roadOneRef);
        TryRoad(new(116, 78, PlainZ + 1), new(116, 83, PlainZ + 1), roadOneRef);
        TryRoad(new(130, 78, PlainZ + 1), new(130, 83, PlainZ + 1), roadOneRef);
        // Hillside Z=7 upper terrace street
        TryRoad(new(112, 69, PlainZ + 2), new(136, 69, PlainZ + 2), roadOneRef);
        // Countryside local country lanes (positioned cleanly WEST/EAST of creek X=160..162 so creek stays unbroken!)
        TryRoad(new(146, 122, PlainZ), new(157, 122, PlainZ), roadOneRef);
        TryRoad(new(146, 138, PlainZ), new(157, 138, PlainZ), roadOneRef);
        TryRoad(new(157, 106, PlainZ), new(157, 146, PlainZ), roadOneRef);
        TryRoad(new(164, 120, PlainZ), new(176, 120, PlainZ), roadOneRef);
        TryRoad(new(164, 136, PlainZ), new(176, 136, PlainZ), roadOneRef);
        TryRoad(new(172, 114, PlainZ), new(172, 144, PlainZ), roadOneRef);

        // Sprinkle parked road cars along major urban & suburban streets
        var roadCells = s.World.Voxels
            .Where(v => v.Traffic is { Road: not null, Rail: null, Car: null, Accessory: null })
            .Select(v => v.Position)
            .OrderBy(p => p.X * 1000 + p.Y)
            .ToArray();
        for (int i = 0; i < roadCells.Length; i += 4)
        {
            if (rng.Next(100) > 62) continue;
            var p = roadCells[i];
            var carId = RoadCarIds[rng.Next(RoadCarIds.Length)];
            var plan = DummyCarConstruction.Preview(s.World, p, carId, rng.Next(8));
            if (plan.Legal)
                s = s.Successor(s.Revision, DummyCarConstruction.Apply(s.Construction, plan, s.Clock.Time), s.ConstructionMode);
        }

        // =========================================================================
        // 6. HAND-CRAFTED LANDMARKS & COMPOSITE DISTRICTS
        // =========================================================================
        bool TryPlace(Location at, string id, int? height = null, CityConstructionCaller caller = CityConstructionCaller.LegacyPlayer)
        {
            if (!structCatalog.TryGetValue(id, out var d)) return false;
            try
            {
                var plan = FixedCityConstruction.Preview(Cand(), at, d.Reference, caller, height);
                s = FixedCityConstruction.Commit(s, plan);
                return true;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
        }

        bool TryHalf(Location at, CityStructureDefinition d, int seedIdx)
        {
            try
            {
                var v1 = d.HalfVariants[seedIdx % d.HalfVariants.Length];
                var plan1 = HalfCityConstruction.Preview(Cand(), at, new(d.Reference, HalfSide.Back, v1.Direction, v1.Color));
                s = FixedCityConstruction.Commit(s, plan1);
                var v2 = d.HalfVariants.FirstOrDefault(v => v.Side == 1 && v.Direction % 4 == v1.Direction % 4);
                if (v2 != default)
                {
                    var plan2 = HalfCityConstruction.Preview(Cand(), at, new(d.Reference, HalfSide.Fore, v2.Direction, v2.Color));
                    s = FixedCityConstruction.Commit(s, plan2);
                }
                return true;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
        }

        void TryFenceRect(Location a, Location b, string fenceId)
        {
            if (!groundCatalog.TryGetValue(fenceId, out var g)) return;
            try { s = LandTrading.Commit(s, FenceConstruction.Preview(Cand(), a, b, g.Reference, null)); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        }

        // --- 6a. Civic & Landmark Precinct (Slot 3 cue) ---
        if (!TryPlace(new(98, 108, PlainZ), StructStadium, 2, CityConstructionCaller.LegacyPlayer))
            throw new InvalidOperationException("Failed to place showcase Soccer Stadium.");
        TryFenceRect(new(97, 107, PlainZ), new(108, 113, PlainZ), FenceShrubs);

        // Osaka Castle surrounded by lush parks, temple, and hedge walls
        TryPlace(new(103, 101, PlainZ), StructOsakaCastle, 4);
        TryPlace(new(101, 101, PlainZ), StructPark, 1);
        TryPlace(new(105, 101, PlainZ), StructPark, 1);
        TryPlace(new(103, 103, PlainZ), StructPark, 1);
        TryPlace(new(101, 103, PlainZ), StructTemple, 1);
        TryPlace(new(105, 103, PlainZ), StructPark, 1);
        TryFenceRect(new(101, 101, PlainZ), new(106, 104, PlainZ), FenceHedge);

        // --- 6b. Downtown Skyline & Commercial Core (keep Tokyo Station sightlines open!) ---
        // Tall skyscrapers framed cleanly to the south/east of Tokyo Station
        TryPlace(new(124, 124, PlainZ), StructSkyscraperGlass, 6);
        TryPlace(new(133, 124, PlainZ), StructSkyscraperTri, 6);
        TryPlace(new(116, 124, PlainZ), StructOfficeHeliA, 5);
        TryPlace(new(116, 127, PlainZ), StructOfficeA0, 4);
        TryPlace(new(113, 124, PlainZ), StructOfficeHeliB, 4);
        TryPlace(new(113, 127, PlainZ), StructDeptStore, 3);
        // Low-rise station plaza directly in front of Central Wide Platform (Y=121..122) so Tokyo Station & trains shine!
        TryPlace(new(124, 121, PlainZ), StructPark, 1);
        TryPlace(new(127, 121, PlainZ), StructPark, 1);
        TryPlace(new(130, 121, PlainZ), StructElectronics, 2);
        TryPlace(new(122, 131, PlainZ), StructElectronics, 2);
        TryPlace(new(125, 131, PlainZ), StructOffice2x2, 4);
        TryPlace(new(128, 131, PlainZ), StructMidRiseOffice, 3);
        TryPlace(new(133, 131, PlainZ), StructOfficeA0, 4);
        TryPlace(new(136, 131, PlainZ), StructParking, 3);
        TryPlace(new(108, 123, PlainZ), StructCondo3x2, 4);
        TryPlace(new(108, 126, PlainZ), StructPark, 1);
        TryPlace(new(105, 124, PlainZ), StructCondo2x2Var, 4);
        TryPlace(new(105, 127, PlainZ), StructOffice2x2, 3);
        TryPlace(new(104, 131, PlainZ), StructApt4x2, 3);
        TryPlace(new(108, 131, PlainZ), StructCondo2x2Fix, 3);
        TryPlace(new(114, 131, PlainZ), StructMidRiseOffice, 3);
        TryPlace(new(117, 131, PlainZ), StructDeptStore, 3);
        // Lush continuous Waterfront Park & Promenade overlooking the bay bridge (Y=136..137)
        for (int x = 108; x <= 134; x += 2) TryPlace(new(x, 136, PlainZ), StructPark, 1);
        TryFenceRect(new(108, 136, PlainZ), new(135, 137, PlainZ), FenceWallRail);
        // Green linear parks framing the Steel Girder Viaduct (X=95..97 & X=101..102)
        for (int y = 124; y <= 138; y += 3) TryPlace(new(95, y, PlainZ), StructPark, 1);
        for (int y = 126; y <= 138; y += 3) TryPlace(new(101, y, PlainZ), StructPark, 1);

        // Station Boulevard frontage (north of Tokyo Station)
        TryPlace(new(115, 115, PlainZ), StructMidRiseOffice, 3);
        TryPlace(new(118, 115, PlainZ), StructOffice2x2, 4);
        TryPlace(new(133, 115, PlainZ), StructOffice2x2, 4);
        TryPlace(new(136, 115, PlainZ), StructDeptStore, 3);
        TryPlace(new(140, 115, PlainZ), StructCondo2x2Fix, 3);

        // --- 6c. Port & Reclaimed Waterfront Peninsula (Slots 1 & 6 cues) ---
        TryPlace(new(95, 146, PlainZ), StructPortContainerEW, 2);
        TryPlace(new(95, 149, PlainZ), StructPortContainerEW, 2);
        TryPlace(new(91, 138, PlainZ), StructPortContainerNS, 2);
        TryPlace(new(95, 138, PlainZ), StructFactory, 3);
        TryPlace(new(91, 145, PlainZ), StructFactory, 3);
        TryPlace(new(100, 149, PlainZ), StructPortPassenger, 1);
        TryPlace(new(101, 149, PlainZ), StructPortPier, 1);
        TryPlace(new(102, 149, PlainZ), StructPortPier, 1);
        for (int x = 96; x <= 102; x += 2) TryPlace(new(x, 142, PlainZ), StructWarehouse, 1);
        for (int y = 136; y <= 142; y += 2) TryPlace(new(92, y, PlainZ), StructWarehouse, 1);
        TryPlace(new(146, 140, PlainZ), StructWarehouse, 1);
        TryPlace(new(147, 140, PlainZ), StructWarehouse, 1);
        TryPlace(new(146, 142, PlainZ), StructPortPassenger, 1);

        // --- 6d. Fill Downtown Commercial/Shopper Streets (reduced Mirror tower spam, open sightlines!) ---
        string[] downtownSmall =
        [
            StructOffice1x1, StructMixed1x1, StructMixed1x1, StructConvenience,
            StructBeefBowl, StructBurger, StructBento, StructApt1x1, StructResConvenience,
            StructOffice1x1, StructConvenience, StructMirror1x1
        ];
        for (int y = 113; y <= 134; y++)
        for (int x = 104; x <= 140; x++)
        {
            // Keep Tokyo Station front plaza (X=122..131, Y=121..122) low-rise!
            if (x is >= 122 and <= 131 && y is >= 121 and <= 122) continue;
            if (rng.Next(100) > 64) continue;
            var at = new Location(x, y, PlainZ);
            if (!IsFlatVacant(s.World, at)) continue;
            var pick = downtownSmall[rng.Next(downtownSmall.Length)];
            int? h = pick == StructOffice1x1 ? 2 + rng.Next(2)
                : pick == StructMixed1x1 ? 2
                : pick == StructApt1x1 ? 2 + rng.Next(2) : null;
            TryPlace(at, pick, h);
        }

        // --- 6e. Hillside Commuter Suburbs (Slot 7 cue: Z=5, Z=6, Z=7 tiers!) ---
        var halfHouses = city.Structures.Where(d => d.Kind == CityStructureKind.Half).ToArray();
        string[] suburbSmall = [StructTractHouse, StructDetached, StructPrivateSmall, StructSmallHouse, StructResConvenience, StructApt1x1];
        string[] suburbMid = [StructCondo2x2Fix, StructCondo3x2, StructApt4x2, StructCondo1x3, StructPark];

        for (int y = 100; y <= 111; y += 3)
        for (int x = 114; x <= 145; x += 4)
        {
            if (rng.Next(100) > 58) continue;
            var at = new Location(x, y, PlainZ);
            if (!IsFlatVacant(s.World, at)) continue;
            var pick = suburbMid[rng.Next(suburbMid.Length)];
            TryPlace(at, pick, pick == StructCondo3x2 ? 3 : null);
        }

        int halfIdx = 0;
        (int X0, int X1, int Y0, int Y1, int Level, int Density)[] suburbZones =
        [
            (113, 146, 100, 111, PlainZ, 60),
            (103, 148, 88, 96, PlainZ, 62),
            (106, 142, 77, 84, PlainZ + 1, 58),
            (110, 138, 66, 73, PlainZ + 2, 48),
            // Compact western suburban pocket (forests frame the rest cleanly for smaller payload!)
            (84, 95, 104, 126, PlainZ, 44),
        ];
        foreach (var (x0, x1, y0, y1, level, density) in suburbZones)
        {
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (rng.Next(100) > density) continue;
                var at = new Location(x, y, level);
                if (!IsFlatVacant(s.World, at)) continue;
                if (halfHouses.Length > 0 && rng.Next(100) < 42)
                    TryHalf(at, halfHouses[halfIdx++ % halfHouses.Length], halfIdx);
                else
                {
                    var pick = suburbSmall[rng.Next(suburbSmall.Length)];
                    TryPlace(at, pick, pick == StructApt1x1 ? 2 : null);
                }
            }
        }
        TryFenceRect(new(116, 91, PlainZ), new(124, 93, PlainZ), FenceWhite);
        TryFenceRect(new(138, 91, PlainZ), new(144, 93, PlainZ), FenceBrick);

        // =========================================================================
        // 7. COUNTRYSIDE VALLEY: UNBROKEN CREEK, LUSH RICE PADDIES, FARMS & GREENHOUSES (Slot 8 cue)
        // =========================================================================
        var creekRef = groundCatalog[CreekId].Reference;
        void TryCreek(Location a, Location b)
        {
            try { s = LandTrading.Commit(s, CreekConstruction.Preview(Cand(), a, b, creekRef)); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        }
        // Continuous unbroken winding countryside stream (X=159..162, strictly clear of all roads!)
        TryCreek(new(161, 100, PlainZ), new(161, 114, PlainZ));
        TryCreek(new(159, 114, PlainZ), new(161, 114, PlainZ));
        TryCreek(new(159, 114, PlainZ), new(159, 128, PlainZ));
        TryCreek(new(159, 128, PlainZ), new(162, 128, PlainZ));
        TryCreek(new(162, 128, PlainZ), new(162, 144, PlainZ));
        TryCreek(new(160, 144, PlainZ), new(162, 144, PlainZ));
        TryCreek(new(160, 144, PlainZ), new(160, 149, PlainZ));

        // Rural farmhouses & countryside temple nestled beside the valley lanes
        Location[] farmhouseSites =
        [
            new(153, 118, PlainZ), new(153, 125, PlainZ), new(164, 116, PlainZ), new(169, 116, PlainZ),
            new(153, 134, PlainZ), new(164, 132, PlainZ), new(169, 134, PlainZ), new(174, 126, PlainZ),
            new(154, 142, PlainZ), new(174, 140, PlainZ), new(178, 118, PlainZ), new(178, 134, PlainZ),
        ];
        for (int i = 0; i < farmhouseSites.Length; i++)
        {
            var id = i == 3 ? StructTemple : (i % 3 == 0 ? StructFarmhouse2x2 : i % 3 == 1 ? StructFarmhouse2x1 : StructFarmhouse1x2);
            TryPlace(farmhouseSites[i], id);
        }

        // Rich, tight agricultural patchwork of rice paddies, farmlands, vinyl greenhouses & rural plots
        var riceCovers = city.Ground.Where(d => d.Handler == "rice" && !d.ComputerCannotBuild).Select(d => d.Reference).ToArray();
        var farmCovers = city.Ground.Where(d => d.Handler == "land-0d" && !d.ComputerCannotBuild).Select(d => d.Reference).ToArray();
        var vinylCovers = city.Ground.Where(d => d.Handler == "vinyl" && !d.ComputerCannotBuild).Select(d => d.Reference).ToArray();
        var randomCovers = city.Ground.Where(d => d.Handler == "random-land" && !d.ComputerCannotBuild).Select(d => d.Reference).ToArray();

        for (int y = 101; y <= 155; y += 3)
        for (int x = 146; x <= 186; x += 3)
        {
            cancel.ThrowIfCancellationRequested();
            int w = 2 + (rng.Next(100) < 60 ? 1 : 0);
            int h = 2 + (rng.Next(100) < 60 ? 1 : 0);
            // Shrink to 2x2 if 3x3 clips a track/road/creek so fields hug corridors closely!
            while (w >= 2 && h >= 2)
            {
                bool ok = true;
                for (int dx = 0; dx < w && ok; dx++)
                for (int dy = 0; dy < h && ok; dy++)
                    ok = IsFlatVacant(s.World, new(x + dx, y + dy, PlainZ));
                if (ok) break;
                if (w > 2) w--; else if (h > 2) h--; else { w = 0; break; }
            }
            if (w < 2) continue;

            int roll = rng.Next(100);
            DefinitionReference cover = roll < 46 && riceCovers.Length > 0 ? riceCovers[rng.Next(riceCovers.Length)]
                : roll < 78 && farmCovers.Length > 0 ? farmCovers[rng.Next(farmCovers.Length)]
                : roll < 90 && vinylCovers.Length > 0 ? vinylCovers[rng.Next(vinylCovers.Length)]
                : randomCovers[rng.Next(randomCovers.Length)];
            try
            {
                s = LandTrading.Commit(s, StaticGroundConstruction.Preview(
                    Cand(), new(x, y, PlainZ), new(x + w - 1, y + h - 1, PlainZ), "cover", cover));
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        }

        // =========================================================================
        // 8. MIXED FORESTS ON HILLSIDE SLOPES, MOUNTAIN RIDGES & SCENIC BUFFERS
        // =========================================================================
        var forestRefs = ForestIds.Where(groundCatalog.ContainsKey).Select(id => groundCatalog[id].Reference).ToArray();
        var bambooRef = groundCatalog[ForestBamboo].Reference;
        s = PlantMixedForests(s, space, forestRefs, bambooRef, rng, cancel);

        // =========================================================================
        // 9. COMPLETE ALL CONSTRUCTION SITES & VERIFY MOVING TRAINS
        // =========================================================================
        int maxMinutes = 6 * 1440;
        for (int m = 0; m < maxMinutes; m++)
        {
            cancel.ThrowIfCancellationRequested();
            if (s.World.City!.State.Structures.All(st => st.Construction.IsEmpty))
                break;
            s.AdvanceOneMinute();
        }
        int remainingSites = s.World.City!.State.Structures.Count(st => !st.Construction.IsEmpty);
        if (remainingSites > 0)
            throw new InvalidOperationException($"Showcase build left {remainingSites} unfinished construction sites.");

        // Advance one hour so trains cruise smoothly at natural intervals
        for (int m = 0; m < 60; m++) s.AdvanceOneMinute();

        MixedWire.ValidateAdmission(s);
        VerifyTrainsMove(s);

        return s;
    }

    static bool IsFlatVacant(MixedWorld world, Location p)
    {
        if (!world.Terrain.Space.ContainsVoxel(p)) return false;
        if (world.Terrain.At(p).Relation != GroundRelation.Ground) return false;
        if (world.Terrain.OccupantAt(p) != null) return false;
        return world.Spatial.At(p).Status == VoxelStatus.Vacant;
    }

    static TerrainWorld BuildTerrain(WorldSpace space, CancellationToken cancel)
    {
        int rw = 2 * H, rh = V;
        var rgba = new byte[rw * rh * 4];

        static double SmoothStep(double edge0, double edge1, double x)
        {
            double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
            return t * t * (3.0 - 2.0 * t);
        }

        static double RidgeNoise(double x, double y)
        {
            double a = Math.Sin(x * 0.09 + y * 0.04) * Math.Cos(y * 0.08 - x * 0.03);
            double b = Math.Sin(x * 0.17 - y * 0.13 + 1.4) * 0.5;
            double c = Math.Cos(x * 0.29 + y * 0.23 - 0.7) * 0.25;
            return (a + b + c) / 1.75;
        }

        for (int v = 0; v < V; v++)
        {
            cancel.ThrowIfCancellationRequested();
            for (int h = 0; h < H; h++)
            {
                var loc = space.ToLocation(new(h, v, 0));
                int x = loc.X, y = loc.Y;

                double elev = PlainZ;

                // 1) Southern & Central Crescent Sea Bay (Z = 2, WaterLevel = 4).
                double bayNorthEdge = 152.5
                    - 13.5 * Math.Exp(-Math.Pow((x - 121.0) / 11.5, 2))
                    + 2.2 * Math.Sin(x * 0.16);
                if (x >= 87 && x <= 107 && y >= 130 && y <= 155)
                    bayNorthEdge = Math.Max(bayNorthEdge, 155.5);
                if (x >= 136 && x <= 185 && y <= 156)
                    bayNorthEdge = Math.Max(bayNorthEdge, 156.5);

                double swHeadland = Math.Exp(-(Math.Pow((x - 74.0) / 18.0, 2) + Math.Pow((y - 178.0) / 22.0, 2)));
                double seIsland = Math.Exp(-(Math.Pow((x - 160.0) / 20.0, 2) + Math.Pow((y - 184.0) / 18.0, 2)));

                if (y > bayNorthEdge)
                {
                    double depth = SmoothStep(bayNorthEdge, bayNorthEdge + 4.0, y);
                    elev = PlainZ - 3.0 * depth;
                    double headlandRise = Math.Max(swHeadland, seIsland);
                    if (headlandRise > 0.28)
                    {
                        double hFactor = SmoothStep(0.28, 0.72, headlandRise);
                        elev = Math.Max(elev, 2.2 + hFactor * (5.6 + 1.8 * RidgeNoise(x, y)));
                    }
                }

                // 2) Organic Hillside Commuter Suburb Terraces (gently wavy contour edge!)
                double wave = 1.6 * Math.Sin(x * 0.15) + 0.8 * Math.Cos(x * 0.27);
                if (x >= 96 && x <= 152 && y >= 58 && y <= 90)
                {
                    double tier1 = SmoothStep(87.5 + wave, 84.5 + wave, y);
                    double tier2 = SmoothStep(75.5 + wave * 0.8, 72.5 + wave * 0.8, y);
                    elev = Math.Max(elev, PlainZ + tier1 + tier2);
                }

                // 3) Northern, Northeastern & Far-Eastern Mountain Ridges (closer & greener!)
                double northMtn = SmoothStep(74.0 + wave * 2.0, 46.0, y) * SmoothStep(80.0, 122.0, x);
                double farEastMtn = SmoothStep(176.0, 200.0, x);
                double farWestHills = SmoothStep(86.0, 62.0, x) * SmoothStep(148.0, 96.0, y);
                double mtnWeight = Math.Clamp(northMtn + farEastMtn * 0.9 + farWestHills * 0.75, 0.0, 1.0);
                if (mtnWeight > 0.01)
                {
                    double ridge = 3.2 + 2.6 * (0.5 + 0.5 * RidgeNoise(x, y));
                    elev = Math.Max(elev, PlainZ + mtnWeight * ridge);
                }

                // 4) Strictly lock flat rail/urban/stadium/port/valley footprints to PlainZ = 5
                bool flatDowntown = x >= 94 && x <= 147 && y >= 94 && y <= 137;
                bool flatPortPeninsula = x >= 89 && x <= 106 && y >= 132 && y <= 153;
                bool flatEastApproach = x >= 136 && x <= 148 && y >= 135 && y <= 151;
                bool flatCountryside = x >= 146 && x <= 180 && y >= 95 && y <= 153;
                bool flatBayChannel = x >= 110 && x <= 132 && y >= 143 && y <= 153;
                // Keep Z=6 and Z=7 suburb street corridors cleanly level
                bool flatSuburb6 = x >= 106 && x <= 142 && y >= 78 && y <= 83;
                bool flatSuburb7 = x >= 110 && x <= 138 && y >= 67 && y <= 71;
                if (flatDowntown || flatPortPeninsula || flatEastApproach || flatCountryside) elev = PlainZ;
                if (flatSuburb6) elev = PlainZ + 1;
                if (flatSuburb7) elev = PlainZ + 2;
                if (flatBayChannel) elev = 2.0;

                double clamped = Math.Clamp(elev, 1.0, Z - 2.0);
                byte val = (byte)Math.Clamp((int)Math.Round((clamped + 0.12) / Z * 255.0), 0, 255);
                int px0 = 2 * h + (v % 2);
                for (int dx = 0; dx < 2; dx++)
                {
                    int px = Math.Min(rw - 1, px0 + dx);
                    int idx = (v * rw + px) * 4;
                    rgba[idx] = val; rgba[idx + 1] = val; rgba[idx + 2] = val; rgba[idx + 3] = 255;
                }
                if (h == 0 && (v % 2) == 1)
                {
                    int idx = (v * rw) * 4;
                    rgba[idx] = val; rgba[idx + 1] = val; rgba[idx + 2] = val; rgba[idx + 3] = 255;
                }
            }
        }

        var sha = Convert.ToHexStringLower(SHA256.HashData(rgba));
        var hmRequest = new HeightmapWorldRequest(WorldCreationProfile.Id, "Bay & Valley Showcase",
            new(H, V, Z), WaterLevel, new(sha, "image/png", rgba.Length, rw, rh, 1));
        return HeightmapTerrain.Create(hmRequest, new HeightmapRaster(rw, rh, rgba), TerrainProfiles.Bundled, cancel);
    }

    static TerrainWorld ApplyWaterfrontTerraces(TerrainWorld terrain, WorldSpace space)
    {
        var draft = new CornerTerrainDraft(terrain);
        // Sculpt crisp concrete seawall terraces wherever shoreline cells sit at WaterLevel (Z=4)
        // along the downtown waterfront (X=108..135, Y=137..141) and Port Peninsula shore (X=106..109, Y=138..154)!
        for (int y = 137; y <= 141; y++)
        for (int x = 108; x <= 135; x++)
        {
            var p = new Location(x, y, WaterLevel);
            if (!space.ContainsVoxel(p)) continue;
            var st = space.ToStorage(p);
            if (draft.Cell(st.H, st.V).Ground != WaterLevel) continue;
            var plan = TerraceTerrain.Preview(draft, p, "placeTerrace");
            if (plan.Legal) TerraceTerrain.Apply(draft, plan);
        }
        for (int y = 138; y <= 154; y++)
        for (int x = 106; x <= 109; x++)
        {
            var p = new Location(x, y, WaterLevel);
            if (!space.ContainsVoxel(p)) continue;
            var st = space.ToStorage(p);
            if (draft.Cell(st.H, st.V).Ground != WaterLevel) continue;
            var plan = TerraceTerrain.Preview(draft, p, "placeTerrace");
            if (plan.Legal) TerraceTerrain.Apply(draft, plan);
        }
        return draft.Finish();
    }

    static MixedSessionState PlantMixedForests(MixedSessionState s, WorldSpace space,
        DefinitionReference[] forestRefs, DefinitionReference bambooRef, Random rng, CancellationToken cancel)
    {
        if (forestRefs.Length == 0) return s;

        void TryPlantPatch(Location p0, int sx, int sy, DefinitionReference species)
        {
            var p1 = new Location(p0.X + sx - 1, p0.Y + sy - 1, p0.Z);
            if (!space.ContainsVoxel(p0) || !space.ContainsVoxel(p1)) return;
            if (s.World.Terrain.At(p0).Relation != GroundRelation.Ground) return;
            try
            {
                var plan = ForestConstruction.Preview(
                    new CityCandidate(s.Construction, s.Clock.Capture(), s.Random.Capture()), p0, p1, species);
                if (plan.Cells.Any(c => c.Status == "placeable"))
                    s = LandTrading.Commit(s, plan);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
        }

        // 1) Plant decorative wooded tree belts along the hillside suburb green slopes (Y=85..87 & Y=73..75)
        //    so the hillside terraces look lush and organic instead of bare stripes!
        for (int x = 98; x <= 148; x += 4)
        {
            foreach (int slopeY in new[] { 86, 74 })
            {
                if (rng.Next(100) > 65) continue;
                var probe = new Location(x, slopeY, 0);
                if (!space.ContainsHorizontal(probe)) continue;
                var st = space.ToStorage(probe);
                int g = s.World.Terrain.Cell(st.H, st.V).Ground;
                if (g >= PlainZ) TryPlantPatch(new(x, slopeY, g), 3, 2, forestRefs[rng.Next(forestRefs.Length)]);
            }
        }

        // 2) Plant green copses around the Civic Precinct & Port buffer to soften flat plain transitions
        Location[] scenicGroves =
        [
            new(96, 101, PlainZ), new(108, 100, PlainZ), new(92, 114, PlainZ), new(92, 128, PlainZ),
            new(146, 102, PlainZ), new(152, 102, PlainZ), new(158, 102, PlainZ), new(164, 102, PlainZ),
            new(158, 116, PlainZ), new(162, 124, PlainZ), new(158, 134, PlainZ), new(163, 140, PlainZ),
        ];
        foreach (var gPos in scenicGroves)
            TryPlantPatch(gPos, 2, 2, rng.Next(100) < 35 ? bambooRef : forestRefs[rng.Next(forestRefs.Length)]);

        // 3) Mixed-species forests across mountain ridges, headlands, and outer borders.
        //    Step 5x5 on ridges/scenic rim and 6x6 on deep outer border to stay compact (< 4 MB visual payload!).
        for (int v = 4; v < V - 4; v += 5)
        for (int h = 4; h < H - 4; h += 5)
        {
            cancel.ThrowIfCancellationRequested();
            var anchor = space.ToLocation(new(h, v, 0));
            var st = space.ToStorage(anchor);
            int g = s.World.Terrain.Cell(st.H, st.V).Ground;
            if (g < PlainZ) continue;

            int x = anchor.X, y = anchor.Y;
            bool inDowntown = x >= 94 && x <= 146 && y >= 94 && y <= 146;
            bool inSuburbTerrace = x >= 104 && x <= 144 && y >= 66 && y <= 94;
            bool inRuralCenter = x >= 146 && x <= 182 && y >= 101 && y <= 152;
            if (inDowntown || inSuburbTerrace) continue;
            if (inRuralCenter && rng.Next(100) < 82) continue;

            bool deepOuter = h < 18 || h > 110 || v < 36 || v > 220;
            int chance = deepOuter ? 45 : (g >= 7 ? 84 : g == 6 ? 70 : 48);
            if (rng.Next(100) > chance) continue;

            DefinitionReference species = inRuralCenter && rng.Next(100) < 50
                ? bambooRef
                : g >= 8 ? forestRefs[rng.Next(2)] : forestRefs[rng.Next(forestRefs.Length)];
            TryPlantPatch(new(x, y, g), 4, 4, species);
        }
        return s;
    }

    static void VerifyTrainsMove(MixedSessionState state)
    {
        var saved = SaveCodec.Write(state);
        var copy = SaveCodec.ReadWorld(saved,
            (r, c, p) => TerrainProfiles.Bundled.Covers(r, c, p) ? TerrainProfiles.Bundled : null,
            (r, c, p) => RailwayProfiles.Bundled.Terrain.Covers(TerrainProfile.Ruleset, TerrainProfile.ContentVersion, p) ? RailwayProfiles.Bundled : null).Mixed!;

        var startHeads = copy.Fleet!.Trains.ToDictionary(
            t => t.Id,
            t => ((FleetCarState.Inside)t.Head.State).Location);
        var movedSteps = copy.Fleet!.Trains.ToDictionary(t => t.Id, _ => 0);
        var lastHeads = new Dictionary<long, Location>(startHeads);
        var prevHeadings = copy.Fleet!.Trains.ToDictionary(
            t => t.Id,
            t => ((FleetCarState.Inside)t.Head.State).Heading);
        for (int m = 0; m < 900; m++)
        {
            copy.AdvanceOneMinute();
            foreach (var t in copy.Fleet!.Trains)
            {
                if (t.Head.State is not FleetCarState.Inside head)
                    throw new InvalidOperationException($"Showcase train {t.Id} left the track at minute {m}.");
                if (head.Location != lastHeads[t.Id])
                {
                    // Detect unexpected 180-degree reversal (which happens on a rear-end collision/bounce).
                    if (head.Heading == prevHeadings[t.Id].Opposite)
                        throw new InvalidOperationException($"Showcase train {t.Id} reversed (possible collision) at {head.Location} minute {m}.");
                    movedSteps[t.Id]++;
                    lastHeads[t.Id] = head.Location;
                    prevHeadings[t.Id] = head.Heading;
                }
            }
        }
        foreach (var (id, steps) in movedSteps)
            if (steps < 100)
                throw new InvalidOperationException($"Showcase motion check failed: train {id} only moved {steps} cells in 900 minutes.");
    }
}
