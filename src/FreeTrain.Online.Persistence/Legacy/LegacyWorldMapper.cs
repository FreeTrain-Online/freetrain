using System.Buffers.Binary;
using System.Globalization;

namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>P10-04: maps an adapted <see cref="LegacyWorld"/> (P10-03) to the typed
/// <see cref="LegacyWorldModel"/>. See doc/parity/parity-legacy-import-model.md.
/// <para>Every family keeps its source object IDs. Nothing is resolved, omitted by contribution or
/// revalidated here (P10-05, P10-06); no ExAV method, callback or CLR type is activated. A placed
/// object of a type the port does not know is an omission, not a failure (cascade
/// unknown-placed-type). A structural defect of a known type is a
/// <see cref="LegacySaveFormatException"/> with the object's offset.</para>
/// <para>Types no sample holds are mapped from the pinned source's field names
/// ("source-derived", <see cref="SourceDerivedTypes"/>). If such an object's members are not
/// those names, it is omitted as <see cref="LegacyOmissionReason.UnexpectedLayout"/>.</para></summary>
public static class LegacyWorldMapper
{
    /// <summary>A member of a known type is missing or holds the wrong kind of value.</summary>
    public const string InvalidMember = "invalidMember";
    /// <summary>A rail pattern ID outside ExAV's four built-in tables (IMPORT-F08: ExAV returns null).</summary>
    public const string UnknownRailPattern = "unknownRailPattern";
    /// <summary>A direction index outside 0–7.</summary>
    public const string InvalidDirection = "invalidDirection";
    /// <summary>The voxel index is not ExAV's 8×8 block layout of the world's size.</summary>
    public const string InvalidVoxelIndex = "invalidVoxelIndex";
    /// <summary>A voxel's own location differs from its position in the index.</summary>
    public const string VoxelLocationMismatch = "voxelLocationMismatch";

    public static LegacyWorldModel Map(LegacyWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        try { return new Mapper(world).Run(); }
        catch (MemberException e) { throw new LegacySaveFormatException(InvalidMember, e.At.Offset, e.At.Line, e.At.Column, e.Message, e); }
    }

    // ------------------------------------------------------------------------------------ type registry

    private const string Rail = "freetrain.world.rail.";
    private const string Structs = "freetrain.world.structs.";

    /// <summary>Voxel types by kind. ExAV stores exactly these in <c>World.voxels</c> (every
    /// <c>AbstractVoxelImpl</c> subclass of the pinned tree that is placed), and <see cref="FenceVoxel"/>.</summary>
    internal static readonly IReadOnlyDictionary<string, LegacyVoxelKind> VoxelTypes = new Dictionary<string, LegacyVoxelKind>(StringComparer.Ordinal)
    {
        ["freetrain.world.terrain.MountainVoxel"] = LegacyVoxelKind.Mountain,
        ["freetrain.world.terrain.terrace.TerraceVoxel"] = LegacyVoxelKind.Terrace,
        ["freetrain.world.TrafficVoxel"] = LegacyVoxelKind.Traffic,
        [Rail + "BridgePierVoxel+DefaultImpl"] = LegacyVoxelKind.BridgePier,
        [Rail + "BridgePierVoxel+SlopeNEImpl"] = LegacyVoxelKind.BridgePier,
        [Rail + "BridgeRailContributionImpl+PierTop1Impl"] = LegacyVoxelKind.BridgePier,
        [Rail + "BridgeRailContributionImpl+PierBody1Impl"] = LegacyVoxelKind.BridgePier,
        [Rail + "BridgeRailContributionImpl+PierTop2Impl"] = LegacyVoxelKind.BridgePier,
        [Rail + "BridgeRailContributionImpl+PierBody2Impl"] = LegacyVoxelKind.BridgePier,
        [Rail + "SlopeRailRoad+SlopeFillerVoxel"] = LegacyVoxelKind.SlopeFiller,
        [Rail + "SlopeRailRoad+SlopeSupportVoxel"] = LegacyVoxelKind.SlopeSupport,
        ["freetrain.world.land.StaticLandVoxel"] = LegacyVoxelKind.Land,
        ["freetrain.world.land.creek.eikichiya.CreekVoxel"] = LegacyVoxelKind.Land,
        ["freetrain.world.land.forest.ForestVoxel"] = LegacyVoxelKind.Land,
        ["freetrain.world.land.rice.RiceFieldVoxel"] = LegacyVoxelKind.Land,
        ["freetrain.world.land.vinylhouse.VinylHouseVoxel"] = LegacyVoxelKind.Land,
        ["freetrain.world.land.LandPropertyVoxel"] = LegacyVoxelKind.LandProperty,
        [Rail + "FatPlatform+FatPlatformVoxel"] = LegacyVoxelKind.FatPlatform,
        [Structs + "PThreeDimStructure+VoxelImpl"] = LegacyVoxelKind.Structure,
        [Rail + "RailStationaryStructure+StationaryVoxel"] = LegacyVoxelKind.Structure,
        [Structs + "VarHeightBuilding+VoxelImpl"] = LegacyVoxelKind.Structure,
        [Structs + "ConstructionSite+VoxelImpl"] = LegacyVoxelKind.ConstructionSite,
        ["freetrain.world.structs.hv.HalfDividedVoxel"] = LegacyVoxelKind.HalfVoxel,
    };

    internal static readonly IReadOnlyDictionary<string, LegacyLandKind> LandTypes = new Dictionary<string, LegacyLandKind>(StringComparer.Ordinal)
    {
        ["freetrain.world.land.StaticLandVoxel"] = LegacyLandKind.Static,
        ["freetrain.world.land.creek.eikichiya.CreekVoxel"] = LegacyLandKind.Creek,
        ["freetrain.world.land.forest.ForestVoxel"] = LegacyLandKind.Forest,
        ["freetrain.world.land.rice.RiceFieldVoxel"] = LegacyLandKind.RiceField,
        ["freetrain.world.land.vinylhouse.VinylHouseVoxel"] = LegacyLandKind.VinylHouse,
    };

    internal static readonly IReadOnlyDictionary<string, LegacyRailKind> RailTypes = new Dictionary<string, LegacyRailKind>(StringComparer.Ordinal)
    {
        [Rail + "SingleRailRoad"] = LegacyRailKind.Single,
        [Rail + "JunctionRailRoad"] = LegacyRailKind.Junction,
        [Rail + "SlopeRailRoad"] = LegacyRailKind.Slope,
        [Rail + "BridgeRailContributionImpl+BridgeRail"] = LegacyRailKind.Bridge,
        [Rail + "TunnelRailContributionImpl+TunnelRail"] = LegacyRailKind.Tunnel,
        [Rail + "StealSupportedRailContributionImpl+RailImpl"] = LegacyRailKind.SteelSupported,
        [Rail + "garage.TrainGarageContributionImpl+GarageRail"] = LegacyRailKind.Garage,
        [Rail + "signal.SignalRailRoad"] = LegacyRailKind.Signal,
        [Rail + "PassagewayRail"] = LegacyRailKind.Passageway,
        [Rail + "ThinPlatform+RailRoadImpl"] = LegacyRailKind.PlatformLane,
        [Rail + "FatPlatform+RailRoadImpl"] = LegacyRailKind.PlatformLane,
    };

    /// <summary>The signals of nanashi's PassMonitorSignal and BlockSystem plugins: ordinary straight track with a
    /// <c>type</c> and a <c>direction</c>, as <c>SignalRailRoad</c>. The port has both. A signal another
    /// plugin added to either leaves plain track (D1). BlockSystem's marked blocks (BlockAreaHolder) are left out: the
    /// port finds blocks by itself. Neither plugin is part of ExAV's source.</summary>
    internal static readonly IReadOnlySet<string> PluginSignalTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        Rail + "signal.passmonitor.PassMonitorSignal",
        Rail + "signal.passmonitor.MonitoringPoint",
        Rail + "signal.blocksystem.BlockSystemSignal",
    };

    internal static readonly IReadOnlyDictionary<string, LegacyAccessoryKind> AccessoryTypes = new Dictionary<string, LegacyAccessoryKind>(StringComparer.Ordinal)
    {
        [Rail + "pole.ElectricPole"] = LegacyAccessoryKind.ElectricPole,
        ["freetrain.world.RRCrossing"] = LegacyAccessoryKind.RailroadCrossing,
        ["freetrain.world.road.dummycar.DummyCar"] = LegacyAccessoryKind.ParkedCar,
        ["freetrain.world.road.accessory.RoadAccessory"] = LegacyAccessoryKind.RoadAccessory,
    };

    internal static readonly IReadOnlyDictionary<string, LegacyStructureKind> StructureTypes = new Dictionary<string, LegacyStructureKind>(StringComparer.Ordinal)
    {
        [Rail + "RailStationaryStructure"] = LegacyStructureKind.RailStationary,
        [Structs + "Commercial"] = LegacyStructureKind.Commercial,
        [Structs + "VarHeightBuilding"] = LegacyStructureKind.VarHeightBuilding,
        ["freetrain.world.structs.hv.HVStructure"] = LegacyStructureKind.HalfVoxel,
        ["freetrain.world.soccerstadium.StadiumStructure"] = LegacyStructureKind.Stadium,
    };

    /// <summary>The placeholder ExAV and FreeTrain Ex put on empty ground to carry its fences: a fence host, not a voxel, in the port.</summary>
    internal const string FenceVoxel = "freetrain.contributions.fence.FenceBuilder+DummyVoxel";
    private const string MultipliedPopulation = "freetrain.contributions.population.MultiplierPopulation";
    private const string RoadImpl = "freetrain.contributions.road.AbstractRoadContributionImpl+RoadImpl";
    private const string ThinPlatform = Rail + "ThinPlatform";
    private const string FatPlatform = Rail + "FatPlatform";
    private const string Station = Rail + "Station";
    private const string Train = Rail + "Train";
    private const string TrainCar = Rail + "Train+TrainCar";
    private const string TrainGroup = Rail + "TrainGroup";
    private const string ConstructionSite = Structs + "ConstructionSite";
    private const string Listener = Structs + "StationListenerImpl";
    private const string SpecialListener = Structs + "SpecialStationListenerImpl";
    internal const string Subsidiary = "freetrain.world.subsidiaries.SubsidiaryCompany";
    private const string Contribution = "freetrain.framework.plugin.Contribution+ReferenceImpl";
    private const string RepeatedTimer = "freetrain.world.Clock+RepeatedTimer";
    private const string Holder = "System.DelegateSerializationHolder";
    private const string HalfVoxelReference = "freetrain.world.structs.hv.ContributionReference";
    private const string Tat = Rail + "tattc.TATTrainController";
    private const string Manual = Rail + "manualtc.ManualTrainController";
    private const string SimpleController = Rail + "SimpleTrainControllerImpl+ReferenceImpl";
    private const string DelegationController = Rail + "DelegationTrainControllerImpl+ReferenceImpl";

    /// <summary>The completion targets of the six ExAV <c>ConstructionSite</c> creators.</summary>
    internal static readonly IReadOnlySet<string> CompletionTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "freetrain.contributions.common.FixedSizeStructurePlacementController+CompletionHandler",
        "freetrain.controllers.structs.FixedSizeStructController+CompletionHandler",
        "freetrain.controllers.structs.VarHeightBuildingController+CompletionHandler",
        "freetrain.framework.plugin.generic.MultiSelectorController+CompletionHandler",
        "freetrain.world.development.CommercialStructurePlan",
        "freetrain.world.development.VarHeightBuildingPlan",
    };

    internal static readonly IReadOnlySet<string> PlanTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "freetrain.world.development.CommercialStructurePlan",
        "freetrain.world.development.VarHeightBuildingPlan",
        "freetrain.world.development.LandPlan",
    };

    internal static readonly IReadOnlyDictionary<string, LegacyTatHandlerKind> TatHandlerTypes = new Dictionary<string, LegacyTatHandlerKind>(StringComparer.Ordinal)
    {
        [Rail + "tattc.PassStationHandler"] = LegacyTatHandlerKind.Pass,
        [Rail + "tattc.FixedDurationStationHandler"] = LegacyTatHandlerKind.FixedDuration,
        [Rail + "tattc.OnceADayStationHandler"] = LegacyTatHandlerKind.OnceADay,
        [Rail + "tattc.AdvancedStationHandler"] = LegacyTatHandlerKind.Advanced,
    };

    /// <summary>Every contribution slot the mapper reads, by holder type and member, with its
    /// contract family (doc/parity/legacy-import-contract.json; a test compares the two).
    /// <c>Fence[]</c> array elements are the "fences" family; genre keys of <c>World.otherObjects</c>
    /// are "account-genre-history".</summary>
    internal static readonly IReadOnlyDictionary<(string Type, string Member), string> ContributionSlots = new Dictionary<(string, string), string>
    {
        [(ThinPlatform, "bellSound")] = "departure-bells",
        [(FatPlatform, "bellSound")] = "departure-bells",
        [(Station, "type")] = "stations",
        [(Rail + "signal.SignalRailRoad", "type")] = "signals",
        [(Rail + "pole.ElectricPole", "contrib")] = "electric-poles",
        [(Train, "type")] = "trains",
        [(TrainCar, "type")] = "trains",
        [(RoadImpl, "contribution")] = "roads",
        [("freetrain.world.land.StaticLandVoxel", "contrib")] = "static-land",
        [("freetrain.world.land.creek.eikichiya.CreekVoxel", "contrib")] = "creeks",
        [(Rail + "RailStationaryStructure", "type")] = "rail-side-structures",
        [(Structs + "Commercial", "type")] = "commercial-structures",
        [("freetrain.contributions.common.FixedSizeStructurePlacementController+CompletionHandler", "contribution")] = "construction-sites",
        [("freetrain.controllers.structs.FixedSizeStructController+CompletionHandler", "contribution")] = "construction-sites",
        [("freetrain.controllers.structs.VarHeightBuildingController+CompletionHandler", "contribution")] = "construction-sites",
        [("freetrain.framework.plugin.generic.MultiSelectorController+CompletionHandler", "contribution")] = "construction-sites",
        [("freetrain.world.development.CommercialStructurePlan", "contrib")] = "construction-sites",
        [("freetrain.world.development.VarHeightBuildingPlan", "contrib")] = "construction-sites",
        // Added by P10-04 (source-derived holders; no sample holds them).
        [(Structs + "VarHeightBuilding", "type")] = "var-height-buildings",
        [(HalfVoxelReference, "contrib")] = "half-voxel-structures",
        [("freetrain.world.soccerstadium.StadiumStructure", "type")] = "stadiums",
        [("freetrain.world.land.forest.ForestVoxel", "contrib")] = "plugin-land",
        [("freetrain.world.land.rice.RiceFieldVoxel", "contrib")] = "plugin-land",
        [("freetrain.world.land.vinylhouse.VinylHouseVoxel", "contrib")] = "plugin-land",
        [("freetrain.world.road.dummycar.DummyCar", "contrib")] = "parked-cars",
        [("freetrain.world.road.accessory.RoadAccessory", "contrib")] = "road-accessories",
        [("freetrain.world.development.LandPlan", "contrib")] = "land-plans",
        [("freetrain.world.accounting.Debt", "genre")] = "account-genre-instruments",
        [("freetrain.views.bank.DebtEx", "genre")] = "account-genre-instruments",
        [("freetrain.views.bank.FixedDeposit", "genre")] = "account-genre-instruments",
        [(Manual, "parent")] = "manual-train-controllers",
    };

    /// <summary>Reviewed clock handlers, by declaring type and method, measured in the samples
    /// (doc/parity/parity-legacy-import-model.md): repeated registrations with their interval, and the
    /// one-shots. Other pairs are kept as <see cref="LegacyClockHandlerKind.Unreviewed"/>.</summary>
    internal static readonly IReadOnlyDictionary<(string Type, string Method), long> ReviewedRepeated = new Dictionary<(string, string), long>
    {
        [("freetrain.finance.stock.Economy", "onMajorUpdate")] = 360,
        [("freetrain.finance.stock.Economy", "onMinorUpdate")] = 360,
        [("freetrain.finance.stock.StockCompanyModule", "statusClockHandler")] = 1440,
        [("freetrain.views.bank.BankModule", "statusClockHandler")] = 1440,
        [("freetrain.world.accounting.TransactionHistory+Recorder", "onClock")] = 1440,
        [("freetrain.world.development.DevelopmentAlgorithm", "handleClock")] = 60,
        [("freetrain.world.development.LandValue", "next")] = 600,
        [(Rail + "Platform", "onClockPerDay")] = 1440,
        [(Station, "clockHandlerHour")] = 60,
        [(Station, "clockHandlerDay")] = 1440,
        [(Station, "clockHandlerHourJust")] = 60,
        [(Station, "clockHandlerDayJust")] = 1440,
        [("freetrain.world.soccerstadium.StadiumStructure", "onClock")] = 30 * 1440,
    };

    internal static readonly IReadOnlySet<(string Type, string Method)> ReviewedOneShots = new HashSet<(string, string)>
    {
        (Train, "clockHandler"),
        (Structs + "ConstructionSite+VoxelImpl", "clockHandler"),
        (Subsidiary, "clockHandler"),
        ("freetrain.world.soccerstadium.StadiumStructure", "onNewYear"),
        ("freetrain.world.soccerstadium.Game", "onGameDate"),
        ("freetrain.world.soccerstadium.Game", "onTimeout"),
        ("freetrain.world.soccerstadium.Game", "onStartAudienceReturn"),
        ("freetrain.world.soccerstadium.Game", "onEndAudienceReturn"),
    };

    /// <summary>Mapped types that no sample holds, read by the pinned source's field names.</summary>
    public static IReadOnlySet<string> SourceDerivedTypes => MappedTypes().Where(t => !LegacyProfileTable.Default.Layouts.ContainsKey(t))
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>Every placed-object and root type the mapper reads.</summary>
    public static IReadOnlyList<string> MappedTypes() => VoxelTypes.Keys.Concat(RailTypes.Keys).Concat(AccessoryTypes.Keys).Concat(StructureTypes.Keys)
        .Concat(CompletionTypes).Concat(PlanTypes).Concat(TatHandlerTypes.Keys).Concat(ContributionSlots.Keys.Select(k => k.Type))
        .Concat([RoadImpl, ThinPlatform, FatPlatform, Station, Train, TrainCar, TrainGroup, ConstructionSite, Listener, SpecialListener, Subsidiary, Tat, Manual,
            "freetrain.world.accounting.Debt", "freetrain.views.bank.DebtEx", "freetrain.views.bank.FixedDeposit",
            "freetrain.world.soccerstadium.Game"])
        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    /// <summary>The stated limits of continuing an ExAV world (SAVE-004), in the model.</summary>
    internal static readonly IReadOnlyList<LegacyContinuationLimit> Limits =
    [
        new("SAVE-004-QUEUE", "Clock entries keep their due time, equal-time insertion order (Entry.id) and the queue's next ID; repeated timers keep their interval. Handlers are (target object, declaring type, method) data: none is invoked. P10-06 maps reviewed pairs to port callbacks; an unreviewed pair is reported."),
        new("SAVE-004-HANDLES", "A returned registerRepeated handle is mapped to its RepeatedTimer, never re-registered: the timer's queue entry is the registration (Clock.registerRepeated)."),
        new("SAVE-004-STATIONS", "0.4 stations have no hour/day handles (repeatHandler1/24 load as null), so stable ExAV never moves them to the aligned handlers (Station.clockHandlerHour migrates only when repeatHandler1 != null); their queued clockHandlerHour/Day timers keep the 0.4 phase."),
        new("SAVE-004-RANDOM", "Only the stock economy's System.Random is saved (otherObjects[key+\"rand\"]). SingleEffect.rand, RandomTable.rand and development's Random are unsaved statics: their seeding on import is an owner decision (P8 handoff), not data."),
        new("SAVE-004-DERIVED", "State ExAV rebuilds on load or never saves is not imported: IDeserializationCallback state (IMPORT-F09), cars on voxels (TrafficVoxel._car), rail nodes, event subscriber lists (onVoxelChanged, onEntityRemoved, MajorUpdateEvent) and sprites; the port derives its own."),
        new("SAVE-004-PURCHASE", "A null Train.boughtThisTrain stays null: no purchase time is invented (ECON-D042)."),
    ];

    // ------------------------------------------------------------------------------------ rail patterns

    /// <summary>ExAV's built-in rail patterns (<c>RailPattern.cs</c>, pinned 883cf7d): single
    /// (id, angle1, angle2), junction (12 + i; a third rail at angle2 ± 1), slope (28 + i) and
    /// underground slope (44 + i), each slope with its climb direction, level and z difference.</summary>
    internal static readonly IReadOnlyDictionary<int, LegacyRailPattern> RailPatterns = BuildPatterns();

    private static Dictionary<int, LegacyRailPattern> BuildPatterns()
    {
        var result = new Dictionary<int, LegacyRailPattern>();
        int[,] single = { { 1, 4 }, { 1, 5 }, { 1, 6 }, { 2, 5 }, { 2, 6 }, { 2, 7 }, { 3, 6 }, { 3, 7 }, { 3, 0 }, { 4, 7 }, { 4, 0 }, { 5, 0 } };
        for (var i = 0; i < 12; i++)
            result[i] = new(i, LegacyRailPatternGroup.Single, Dirs(single[i, 0], single[i, 1]), null, null, null);
        int[,] junction = { { 1, 5, -1 }, { 1, 5, 1 }, { 2, 6, -1 }, { 2, 6, 1 }, { 3, 7, -1 }, { 3, 7, 1 }, { 4, 0, -1 }, { 4, 0, 1 },
            { 5, 1, -1 }, { 5, 1, 1 }, { 6, 2, -1 }, { 6, 2, 1 }, { 7, 3, -1 }, { 7, 3, 1 }, { 0, 4, -1 }, { 0, 4, 1 } };
        for (var i = 0; i < 16; i++)
            result[12 + i] = new(12 + i, LegacyRailPatternGroup.Junction,
                Dirs(junction[i, 0], junction[i, 1], (junction[i, 1] + junction[i, 2] + 8) % 8), null, null, null);
        // createSlope(pic, imageIndexX, upDir, zdiff, zangle, visible): four per climb direction 0, 2, 4, 6.
        int[] zdiff = [0, 1, -1, 0];
        for (var i = 0; i < 16; i++)
        {
            var up = i / 4 * 2;
            foreach (var (baseId, group) in new[] { (28, LegacyRailPatternGroup.Slope), (44, LegacyRailPatternGroup.UndergroundSlope) })
                result[baseId + i] = new(baseId + i, group, Dirs(up, (up + 4) % 8), up, i % 4, zdiff[i % 4]);
        }
        return result;

        static int[] Dirs(params int[] d) => d.Order().ToArray();
    }

    // ------------------------------------------------------------------------------------ mapper

    /// <summary>A member problem inside one object, caught per placed object.</summary>
    private sealed class MemberException(LegacyNode at, string detail) : Exception(detail)
    {
        public LegacyNode At { get; } = at;
    }

    private sealed class Mapper(LegacyWorld world)
    {
        private readonly LegacyGraph graph = world.World;
        private readonly List<LegacyContributionReference> contributions = new();
        private readonly List<LegacyOmission> omissions = new();
        private readonly HashSet<int> omitted = new();
        private readonly Dictionary<int, int> listenerHolders = new();
        private readonly Dictionary<int, LegacyListenerReach> listenerReach = new();

        private readonly List<LegacyFenceHost> fenceHosts = new();
        /// <summary>For saves whose slope rails and piers do not name their owner (FreeTrain 1.0).</summary>
        private Dictionary<LegacyLocation, LegacyVoxelEntry> voxelsAt = new();
        private Dictionary<string, List<int>>? byType;
        private LegacyClock? parsedClock;

        /// <summary>Objects of a type in source ID order (positive IDs: inline structs are values).</summary>
        private IEnumerable<(int Id, LegacyClass Node)> OfType(string type) => OfTypes([type]);

        private IEnumerable<(int Id, LegacyClass Node)> OfTypes(IEnumerable<string> types)
        {
            if (byType is null)
            {
                byType = new(StringComparer.Ordinal);
                foreach (var (id, node) in graph.Objects)
                    if (id > 0 && node is LegacyClass c)
                    {
                        if (!byType.TryGetValue(c.TypeName, out var ids)) byType[c.TypeName] = ids = new();
                        ids.Add(id);
                    }
            }
            return types.SelectMany(t => byType.GetValueOrDefault(t) ?? []).Order().Select(id => (id, (LegacyClass)graph.Objects[id])).ToArray();
        }

        public LegacyWorldModel Run()
        {
            var root = world.WorldRoot;
            var size = Location(root, "size");
            var voxels = MapVoxelIndex(root, size);
            voxelsAt = voxels.ToDictionary(v => v.Location);
            for (var i = 0; i < voxels.Count; i++)
                if (voxels[i] is { Kind: LegacyVoxelKind.BridgePier, OwnerId: null } pier && !omitted.Contains(pier.SourceId))
                    voxels[i] = PierOwner(pier);

            var mountains = new List<LegacyMountainVoxel>();
            var terraces = new List<LegacyTerraceVoxel>();
            var traffic = new List<LegacyTrafficVoxel>();
            var derived = new List<LegacyDerivedVoxel>();
            var land = new List<LegacyLandVoxel>();
            var property = new List<LegacyLandPropertyVoxel>();
            foreach (var v in voxels.Where(v => !omitted.Contains(v.SourceId)).OrderBy(v => v.SourceId))
            {
                var c = (LegacyClass)graph.Objects[v.SourceId];
                Guard(v.SourceId, c, "World.voxels", v.Location, () =>
                {
                    switch (v.Kind)
                    {
                        case LegacyVoxelKind.Mountain:
                            mountains.Add(new(v.SourceId, v.Location, (short)Long(c, "heightData"), Long(c, "treePrice"), Bool(c, "owned"), Fences(v.SourceId, c)) { Trees = Trees(c) });
                            break;
                        case LegacyVoxelKind.Terrace:
                            terraces.Add(new(v.SourceId, v.Location, Bytes(c, "heights"), Fences(v.SourceId, c)));
                            break;
                        case LegacyVoxelKind.Traffic:
                            traffic.Add(Traffic(v, c));
                            break;
                        case LegacyVoxelKind.BridgePier or LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport:
                            derived.Add(new(v.SourceId, v.Location, v.Kind, v.TypeName, v.OwnerId ?? throw Missing(c, "owner"), Fences(v.SourceId, c)));
                            break;
                        case LegacyVoxelKind.Land:
                            land.Add(Land(v, c));
                            break;
                        case LegacyVoxelKind.LandProperty:
                            property.Add(new(v.SourceId, v.Location, Fences(v.SourceId, c)));
                            break;
                    }
                });
            }

            parsedClock = Clock(Object(root, "clock"));
            var stations = Stations(voxels);
            var platforms = Platforms(traffic, voxels);
            var structures = Structures(voxels);
            var sites = ConstructionSites(voxels);
            var subsidiaries = OfType(Subsidiary).Select(p => new LegacySubsidiary(p.Id, Ref(p.Node, "owner"), Bool(p.Node, "_isOwned"),
                Long(p.Node, "price"), Long(p.Node, "totalLandValue"))).ToArray();
            var (trains, groups) = Fleet(root);
            var controllers = Controllers(root);
            var development = Development(root);
            var landValue = LandValue(Object(root, "landValue"));
            var account = Account(Object(root, "account"));
            var (histories, markets, bank, stock, speed, links) = OtherObjects(root);
            var listeners = Listeners();

            return new LegacyWorldModel
            {
                Profile = world.Profile,
                Name = String(root, "name") ?? "",
                Size = size,
                WaterLevel = (int)Long(root, "waterLevel"),
                GroundLevels = GroundLevels(root, size),
                Clock = parsedClock,
                Voxels = voxels,
                Mountains = mountains,
                Terraces = terraces,
                Traffic = traffic,
                DerivedVoxels = derived,
                Land = land,
                LandProperty = property,
                Platforms = platforms,
                Stations = stations,
                Listeners = listeners,
                Structures = structures,
                ConstructionSites = sites,
                Subsidiaries = subsidiaries,
                Trains = trains,
                TrainGroups = groups,
                RootTrainGroupId = Ref(root, "rootTrainGroup") ?? throw Missing(root, "rootTrainGroup"),
                TrainControllers = controllers,
                Development = development,
                LandValue = landValue,
                Account = account,
                Histories = histories,
                SubsidiaryMarkets = markets,
                Bank = bank,
                StockMarket = stock,
                SpeedLimit = speed,
                SignalLinks = links,
                // A plan can be read twice: as a construction site's completion and as a search plan's plan.
                Contributions = contributions.DistinctBy(r => (r.HolderId, r.Slot)).OrderBy(r => r.HolderId).ThenBy(r => r.Slot, StringComparer.Ordinal).ToArray(),
                Omissions = omissions.OrderBy(o => o.SourceId).ToArray(),
                Dropped = Dropped(root),
                Defaults = new(GrowthEnabled: true, ColorTestOverride: false),
                ContinuationLimits = Limits,
                FenceHosts = fenceHosts.OrderBy(h => h.SourceId).ToArray(),
            };
        }

        /// <summary>FreeTrain 1.0 piers do not name what they carry: it is the first voxel above that is not a pier
        /// (<c>BridgePierVoxel.electBridgeSupport</c> stacks them down from it). A pier under nothing is omitted.</summary>
        private LegacyVoxelEntry PierOwner(LegacyVoxelEntry pier)
        {
            var at = pier.Location;
            LegacyVoxelEntry? above;
            do
            {
                at = at with { Z = at.Z + 1 };
                above = voxelsAt.GetValueOrDefault(at);
            } while (above is { Kind: LegacyVoxelKind.BridgePier });
            int? owner = above?.Kind switch
            {
                LegacyVoxelKind.Traffic => Object((LegacyClass)graph.Objects[above.SourceId], "_railRoad", optional: true) is not { } rail ? null
                    : rail.TypeName == Rail + "SlopeRailRoad" ? SlopeEntity(rail, at) : above.SourceId,
                LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport => above.OwnerId,
                _ => null,
            };
            if (owner is null) Omit(pier.SourceId, pier.TypeName, LegacyOmissionReason.UnexpectedLayout, "World.voxels: pier under nothing", pier.Location);
            return pier with { OwnerId = owner };
        }

        /// <summary>The slope a rail belongs to. FreeTrain 1.0 does not save it with the rail; the slope's filler
        /// (above its two lower rails) or support (below its two upper ones) names it.</summary>
        private int? SlopeEntity(LegacyClass rail, LegacyLocation at) => Find(rail, "entity") is not null ? Ref(rail, "entity")
            : voxelsAt.GetValueOrDefault(at with { Z = at.Z + (Pattern(rail).Level < 2 ? 1 : -1) }) is
                { Kind: LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport } other ? other.OwnerId : null;

        /// <summary>Maps one placed object. A known (sample-measured) type with a member problem is a
        /// structural error; a source-derived type is omitted instead.</summary>
        private void Guard(int id, LegacyClass c, string where, LegacyLocation? location, Action map)
        {
            try { map(); }
            catch (MemberException e)
            {
                if (LegacyProfileTable.Default.Layouts.ContainsKey(c.TypeName))
                    throw new LegacySaveFormatException(InvalidMember, e.At.Offset, e.At.Line, e.At.Column, e.Message);
                Omit(id, c.TypeName, LegacyOmissionReason.UnexpectedLayout, where + ": " + e.Message, location);
            }
        }

        private void Omit(int id, string type, LegacyOmissionReason reason, string where, LegacyLocation? location)
        {
            if (omitted.Add(id)) omissions.Add(new(id, type, reason, where, location));
        }

        // -------------------------------------------------------------------------------- voxels

        /// <summary><c>SparseVoxelArray.index</c> is <c>Voxel[ceil(H/8), ceil(V/8), Z][8, 8]</c>, where
        /// H and V are World.size.x and .y.</summary>
        private List<LegacyVoxelEntry> MapVoxelIndex(LegacyClass root, LegacyLocation size)
        {
            var array = Object(root, "voxels");
            int h = (int)Long(array, "H"), v = (int)Long(array, "V"), z = (int)Long(array, "Z");
            if ((h, v, z) != (size.X, size.Y, size.Z)) throw Error(InvalidVoxelIndex, array, $"SparseVoxelArray {h}×{v}×{z}, World.size {size}");
            var index = Array(array, "index");
            if (index.Lengths is not [var hb, var vb, var zl] || hb != (h + 7) / 8 || vb != (v + 7) / 8 || zl != z)
                throw Error(InvalidVoxelIndex, index, $"index [{string.Join(",", index.Lengths)}] for {h}×{v}×{z}");
            var result = new List<LegacyVoxelEntry>();
            foreach (var (outer, blockValue) in index.Values.OrderBy(p => p.Key))
            {
                if (blockValue.IsNull) continue;
                if (blockValue.Kind != LegacyValueKind.Reference || graph.Objects[blockValue.ReferenceId] is not LegacyArray { Lengths: [8, 8] } block)
                    throw Error(InvalidVoxelIndex, index, $"index[{outer}] is not an 8×8 block");
                var bz = (int)(outer % zl);
                var bv = (int)(outer / zl % vb);
                var bh = (int)(outer / zl / vb);
                foreach (var (inner, value) in block.Values.OrderBy(p => p.Key))
                {
                    if (value.IsNull) continue;
                    // The index is in ExAV's isometric (h, v) coordinates, not (x, y): World.this[x, y, z]
                    // converts with toHV, and toXYZ converts back.
                    int ph = bh * 8 + (int)(inner / 8), pv = bv * 8 + (int)(inner % 8);
                    var location = ToXyz(ph, pv, bz, size);
                    if (ph >= h || pv >= v || value.Kind != LegacyValueKind.Reference || graph.Objects[value.ReferenceId] is not LegacyClass voxel)
                        throw Error(InvalidVoxelIndex, block, $"index[{outer}][{inner}] at h={ph} v={pv}");
                    var id = value.ReferenceId;
                    if (Find(voxel, "loc") is { } own && own.Kind == LegacyValueKind.Reference && Location(own, voxel) != location)
                        throw Error(VoxelLocationMismatch, voxel, $"{voxel.TypeName} at {Location(own, voxel)} stored at {location}");
                    if (voxel.TypeName == FenceVoxel)
                    {
                        Guard(id, voxel, "World.voxels", location, () =>
                        {
                            if (Fences(id, voxel) is { Any: true } fences) fenceHosts.Add(new(id, location, fences));
                        });
                        continue;
                    }
                    if (!VoxelTypes.TryGetValue(voxel.TypeName, out var kind))
                    {
                        Omit(id, voxel.TypeName, LegacyOmissionReason.UnknownPlacedType, "World.voxels", location);
                        result.Add(new(id, location, LegacyVoxelKind.Unknown, voxel.TypeName, null));
                        continue;
                    }
                    int? owner = null;
                    Guard(id, voxel, "World.voxels", location, () => owner = kind switch
                    {
                        LegacyVoxelKind.BridgePier => Ref(voxel, "owner"),
                        LegacyVoxelKind.SlopeFiller or LegacyVoxelKind.SlopeSupport => Ref(voxel, "_entity"),
                        LegacyVoxelKind.FatPlatform or LegacyVoxelKind.Structure or LegacyVoxelKind.ConstructionSite or LegacyVoxelKind.HalfVoxel =>
                            Ref(voxel, "owner") ?? throw Missing(voxel, "owner"),
                        _ => null,
                    });
                    result.Add(new(id, location, kind, voxel.TypeName, owner));
                }
            }
            return result;
        }

        /// <summary><c>World.toXYZ(h, v, d)</c> (pinned World.cs 406–410).</summary>
        internal static LegacyLocation ToXyz(int h, int v, int d, LegacyLocation size)
        {
            var xx = h - v / 2;
            return new(xx + (size.Y - 1) / 2, h + (v + 1) / 2, d);
        }

        private LegacyFences Fences(int holder, LegacyClass c)
        {
            var slots = new string?[4];
            if (Find(c, "fence") is { Kind: LegacyValueKind.Reference } reference)
            {
                var array = graph.Objects[reference.ReferenceId] as LegacyArray ?? throw new MemberException(c, "fence is not an array");
                if (array.Count != 4) throw new MemberException(array, $"fence has {array.Count} slots");
                foreach (var (i, value) in array.Values)
                    slots[i] = ContributionValue(value, holder, c.TypeName, $"fence[{i}]", "fences", array);
            }
            return new(slots, Find(c, "showFence") is not { } show || Bool(show, c));
        }

        private LegacyTrafficVoxel Traffic(LegacyVoxelEntry v, LegacyClass c)
        {
            LegacyRail? rail = null;
            LegacyRoad? road = null;
            LegacyAccessory? accessory = null;
            if (Object(c, "_railRoad", optional: true) is { } r)
            {
                var id = Ref(c, "_railRoad")!.Value;
                var kind = LegacyRailKind.Signal;
                if (!PluginSignalTypes.Contains(r.TypeName) && !RailTypes.TryGetValue(r.TypeName, out kind)) Omit(id, r.TypeName, LegacyOmissionReason.UnknownPlacedType, "TrafficVoxel._railRoad", v.Location);
                else Guard(id, r, "TrafficVoxel._railRoad", v.Location, () => rail = MapRail(id, r, kind, v.Location));
            }
            if (Object(c, "_road", optional: true) is { } road0)
            {
                var id = Ref(c, "_road")!.Value;
                if (road0.TypeName != RoadImpl) Omit(id, road0.TypeName, LegacyOmissionReason.UnknownPlacedType, "TrafficVoxel._road", v.Location);
                else Guard(id, road0, "TrafficVoxel._road", v.Location, () => road = new(id, road0.TypeName,
                    ContributionMember(road0, "contribution", id), Style(Object(road0, "Road+_style")), Style(Object(road0, "_style")),
                    (byte)Long(Object(road0, "Road+_pattern"), "dirs")));
            }
            if (Object(c, "_accessory", optional: true) is { } a)
            {
                var id = Ref(c, "_accessory")!.Value;
                if (!AccessoryTypes.TryGetValue(a.TypeName, out var kind)) Omit(id, a.TypeName, LegacyOmissionReason.UnknownPlacedType, "TrafficVoxel._accessory", v.Location);
                else Guard(id, a, "TrafficVoxel._accessory", v.Location, () => accessory = kind switch
                {
                    LegacyAccessoryKind.RailroadCrossing => new(id, kind, a.TypeName, null, (int)Long(a, "railDirIndex"), null),
                    LegacyAccessoryKind.ParkedCar => new(id, kind, a.TypeName, ContributionMember(a, "contrib", id), (int)Long(a, "index"), (int)Long(a, "color")),
                    _ => new(id, kind, a.TypeName, ContributionMember(a, "contrib", id), (int)Long(a, "index"), null),
                });
            }
            return new(v.SourceId, v.Location, rail, road, accessory, Fences(v.SourceId, c));
        }

        private static LegacyRoadStyle Style(LegacyClass s) =>
            new((byte)Long(s, "Type"), (byte)Long(s, "Sidewalk"), (byte)Long(s, "_lanes"), (byte)Long(s, "_option"));

        private LegacyRail MapRail(int id, LegacyClass r, LegacyRailKind kind, LegacyLocation at)
        {
            var rail = new LegacyRail(id, kind, r.TypeName, Pattern(r));
            switch (kind)
            {
                case LegacyRailKind.Slope:
                    rail = rail with { SlopeEntityId = SlopeEntity(r, at) ?? throw Missing(r, "entity") };
                    // FreeTrain 1.0 does not save the slope's box; the port takes it from the rails.
                    if (Object((LegacyClass)graph.Objects[rail.SlopeEntityId.Value], "cube", optional: true) is not { } cube) return rail;
                    return rail with
                    {
                        SlopeCorner = Location(cube, "corner"),
                        SlopeSize = new((int)Long(cube, "sx"), (int)Long(cube, "sy"), (int)Long(cube, "sz")),
                    };
                case LegacyRailKind.Bridge or LegacyRailKind.Garage:
                    return rail with { PictureIndex = (int)Long(r, "pictureIndex") };
                case LegacyRailKind.Tunnel:
                    return rail with { PictureIndex = (int)Long(r, "pictureIndex"), TunnelHeights = Bytes(r, "heights"), TunnelSide = Direction(r, "sOrW") };
                case LegacyRailKind.Signal:
                    return rail with
                    {
                        SignalContribution = ContributionValue(Find(r, "type") ?? throw Missing(r, "type"), id, r.TypeName, "type",
                            ContributionSlots[(Rail + "signal.SignalRailRoad", "type")], r),
                        SignalDirection = Direction(r, "direction"),
                    };
                case LegacyRailKind.PlatformLane:
                    rail = rail with { PlatformId = Ref(r, "owner") ?? throw Missing(r, "owner"), LaneIndex = (int)Long(r, "index") };
                    if (r.TypeName != Rail + "ThinPlatform+RailRoadImpl") return rail;
                    var outlook = Object(r, "_outlook");
                    rail = rail with { HasRoof = Bool(r, "_hasRoof") };
                    return outlook.TypeName switch
                    {
                        Rail + "ThinPlatform+PlainPlatform+ReferenceImpl" => rail with { Outlook = LegacyPlatformOutlook.Plain },
                        Rail + "ThinPlatform+StairPlatform" => rail with
                        {
                            Outlook = LegacyPlatformOutlook.Stair, StairUpward = Bool(outlook, "upward"), PassagewayRailType = (int)Long(outlook, "passagewayRailType"),
                        },
                        Rail + "ThinPlatform+PassagewayPlatform" => rail with
                        {
                            Outlook = LegacyPlatformOutlook.Passageway, PassagewayHasBridge = Bool(outlook, "hasBridge"),
                            PassagewayRailType = (int)Long(outlook, "passagewayRailType"),
                        },
                        _ => throw new MemberException(outlook, $"thin platform outlook {outlook.TypeName}"),
                    };
                default:
                    return rail;
            }
        }

        private LegacyRailPattern Pattern(LegacyClass r)
        {
            var pattern = Object(r, "pattern");
            var id = (int)Long(pattern, "id");
            // IMPORT-F08: ExAV's ReferenceImpl.GetRealObject asserts and returns null for an unknown ID,
            // leaving a null pattern in the world. The port rejects it with the object's offset.
            return RailPatterns.TryGetValue(id, out var p) ? p : throw Error(UnknownRailPattern, pattern, $"{r.TypeName}: rail pattern {id}");
        }

        private LegacyLandVoxel Land(LegacyVoxelEntry v, LegacyClass c)
        {
            var kind = LandTypes[c.TypeName];
            var listener = Ref(c, "stationListener", optional: true);
            if (listener is int l) Hold(l, v.SourceId, LegacyListenerReach.LandDefault);
            var voxel = new LegacyLandVoxel(v.SourceId, v.Location, kind, c.TypeName, ContributionMember(c, "contrib", v.SourceId), Bool(c, "owned"),
                Fences(v.SourceId, c), listener);
            return kind switch
            {
                LegacyLandKind.Creek => voxel with { CreekDirection = (int)Long(c, "dir") },
                LegacyLandKind.Forest => voxel with { ForestPatterns = Find(c, "patterns") is { Kind: LegacyValueKind.Reference } ? Bytes(c, "patterns") : null },
                LegacyLandKind.VinylHouse => voxel with { VinylHouseIndex = (int)Long(c, "index") },
                // P10-08 amendment: the sprite cell RiceFieldBuilder chose (RiceFieldVoxel.xIndex/yIndex).
                LegacyLandKind.RiceField => voxel with { RiceX = (int)Long(c, "xIndex"), RiceY = (int)Long(c, "yIndex") },
                _ => voxel,
            };
        }

        // ForestBuilder.create plants on MountainVoxel (setTrees); no ExAV code creates a ForestVoxel.
        private LegacyTrees? Trees(LegacyClass c)
        {
            if (Find(c, "indices") is not { Kind: LegacyValueKind.Reference } || Bytes(c, "indices") is not { Length: > 0 } patterns) return null;
            // Every sprite of a forest is cut from one picture.
            var sprites = Find(c, "patterns") is { Kind: LegacyValueKind.Reference } ? Array(c, "patterns").Values : null;
            return new(sprites is not null && sprites.TryGetValue(0, out var first) ? Picture(first) : null, Picture(Find(c, "ground")), patterns);
        }

        /// <summary>The ID of a sprite's picture, or null without one.</summary>
        private string? Picture(LegacyValue? sprite)
        {
            LegacyClass? At(LegacyValue? v) => v is { Kind: LegacyValueKind.Reference } r && graph.Objects.TryGetValue(r.ReferenceId, out var n) ? n as LegacyClass : null;
            return At(sprite) is { } s && At(Find(s, "picture")) is { } picture && Find(picture, "id") is not null ? String(picture, "id") : null;
        }

        private byte[] GroundLevels(LegacyClass root, LegacyLocation size)
        {
            var array = Array(root, "groundLevels");
            if (array.Lengths is not [var x, var y] || x != size.X || y != size.Y || array.PrimitiveData is null)
                throw Error(InvalidMember, array, $"groundLevels [{string.Join(",", array.Lengths)}] for {size}");
            return array.PrimitiveData;
        }

        // -------------------------------------------------------------------------------- stations, platforms, listeners

        private List<LegacyStation> Stations(List<LegacyVoxelEntry> voxels)
        {
            // MODEL-F08: a removed object can stay reachable (from a queued timer or a market list).
            var placed = voxels.Where(v => v.OwnerId is not null).Select(v => v.OwnerId!.Value).ToHashSet();
            var result = new List<LegacyStation>();
            foreach (var (id, c) in OfType(Station))
            {
                Guard(id, c, "Station", null, () =>
                {
                    var types = All(c, "type").ToArray();
                    var station = ContributionValue(types[0], id, c.TypeName, "type", "stations", c);
                    // The hidden inherited Structure.type slot, recorded under the same family.
                    var structure = types.Length > 1 ? ContributionValue(types[1], id, c.TypeName, "Structure.type", "stations", c) : null;
                    result.Add(new(id, c.TypeName, station, structure, String(c, "_name") ?? "", Location(c, "baseLocation"),
                        (int)Long(c, "gonePassengers"), (int)Long(c, "accumulatedUnloadedPassengers"), (int)Long(c, "accumulatedLoadedPassengers"),
                        Log(Object(c, "trains")), Log(Object(c, "import")), Log(Object(c, "export")),
                        SetMembers(Object(Object(c, "listeners"), "core")),
                        Object(c, "speciallisteners", optional: true) is { } special ? SetMembers(Object(special, "core")) : null,
                        Handle(c, "repeatHandler1"), Handle(c, "repeatHandler24"), Handle(c, "repeatHandler1just"), Handle(c, "repeatHandler24just"))
                    { Detached = !placed.Contains(id) });
                });
            }
            return result;

            static LegacyTransportLog Log(LegacyClass l) =>
                new((int)Long(l, "today"), (int)Long(l, "yesterday"), Double(l, "thisweek"), Double(l, "lastweekperday"));
        }

        private List<LegacyPlatform> Platforms(List<LegacyTrafficVoxel> traffic, List<LegacyVoxelEntry> voxels)
        {
            var lanes = traffic.Where(t => t.Rail?.PlatformId is not null).ToLookup(t => t.Rail!.PlatformId!.Value, t => t.Rail!);
            var placedRails = traffic.Where(t => t.Rail is not null).Select(t => t.Rail!.SourceId).ToHashSet();
            var platformVoxels = voxels.Where(v => v.Kind == LegacyVoxelKind.FatPlatform).ToLookup(v => v.OwnerId!.Value, v => v.SourceId);
            var result = new List<LegacyPlatform>();
            foreach (var (id, c) in OfTypes([ThinPlatform, FatPlatform]))
            {
                Guard(id, c, "Platform", null, () =>
                {
                    var kind = c.TypeName == ThinPlatform ? LegacyPlatformKind.Thin : LegacyPlatformKind.Fat;
                    var laneIds = lanes[id].OrderBy(r => r.LaneIndex).ThenBy(r => r.SourceId).Select(r => r.SourceId).ToArray();
                    if (kind == LegacyPlatformKind.Fat)
                    {
                        // FatPlatform.lanes is YardRailRoad[][]: the lane rails in platform order.
                        var ordered = new List<int>();
                        foreach (var (_, lane) in Array(c, "lanes").Values.OrderBy(p => p.Key))
                            if (lane.Kind == LegacyValueKind.Reference && graph.Objects[lane.ReferenceId] is LegacyArray l)
                                ordered.AddRange(l.Values.OrderBy(p => p.Key).Where(p => p.Value.Kind == LegacyValueKind.Reference).Select(p => p.Value.ReferenceId));
                        laneIds = ordered.ToArray();
                    }
                    result.Add(new(id, kind, c.TypeName, String(c, "name") ?? "", Location(c, "location"), Direction(c, "direction"),
                        (int)Long(c, "length"), ContributionMember(c, "bellSound", id), Ref(c, "_host"), Handle(c, "repeatHandler"), laneIds,
                        platformVoxels[id].Order().ToArray())
                    { Detached = !laneIds.Any(placedRails.Contains) && !platformVoxels[id].Any() });
                });
            }
            return result;
        }

        private void Hold(int listener, int holder, LegacyListenerReach reach)
        {
            listenerHolders.TryAdd(listener, holder);
            listenerReach.TryAdd(listener, reach);
        }

        private List<LegacyStationListener> Listeners()
        {
            // The adapters default 0.4's missing reach sizes to 0 (PROFILE-F04).
            var defaulted = world.Adaptations.Any(a => a.Kind == LegacyAdaptationKind.MemberDefaulted && a.TypeName == Listener && a.Member == "XYSize");
            var result = new List<LegacyStationListener>();
            foreach (var (id, c) in OfType(SpecialListener))
            {
                // P10-07a FIXTURE-F05: a stadium's special listener (SpecialStationListenerImpl: stations,
                // location, population). Its population is the stadium's PopulationImpl, not a contribution.
                Guard(id, c, "SpecialStationListenerImpl", null, () =>
                {
                    var stations = ListItems(Object(c, "stations")).Where(s => s.Kind == LegacyValueKind.Reference).Select(s => s.ReferenceId).ToArray();
                    result.Add(new(id, listenerHolders.TryGetValue(id, out var holder) ? holder : null, Location(c, "location"), stations, null, 0, 0,
                        LegacyListenerReach.AsWritten) { Special = true });
                });
            }
            foreach (var (id, c) in OfType(Listener))
            {
                var stations = ListItems(Object(c, "stations")).Where(s => s.Kind == LegacyValueKind.Reference).Select(s => s.ReferenceId).ToArray();
                string? population = null;
                var helper = Object(c, "population", optional: true);
                // FreeTrain Ex wraps a contribution's population (MultiplierPopulation: factor, core); the port
                // takes the factor from the contribution, as ExAV does.
                if (helper is { TypeName: MultipliedPopulation }) helper = Object(helper, "core", optional: true);
                if (helper is not null && Object(helper, "reference", optional: true) is { } reference)
                    population = String(reference, "id");
                int xy = (int)Long(c, "XYSize"), z = (int)Long(c, "ZSize");
                // MODEL-F01 (PROFILE-F04): stable ExAV loads a 0.4 listener with XYSize = ZSize = 0
                // (fields added without [OptionalField] or a load-time default), and getPopulation's
                // Math.Min(p, v * XYSize * Math.Max(1, ZSize / 4) + 10) then caps it at 10 people,
                // whatever the land value: an obvious load defect, not a 0.4 rule (0.4 had no cap).
                // The port takes the reach the creator would have passed: (1, 1) for land (the
                // two-argument constructor) and the structure footprint for structures.
                var reach = defaulted && xy == 0 && z == 0 ? listenerReach.GetValueOrDefault(id, LegacyListenerReach.LandDefault) : LegacyListenerReach.AsWritten;
                result.Add(new(id, listenerHolders.TryGetValue(id, out var holder) ? holder : null, Location(c, "location"), stations, population, xy, z, reach));
            }
            return result.OrderBy(l => l.SourceId).ToList();
        }

        // -------------------------------------------------------------------------------- structures

        private List<LegacyStructure> Structures(List<LegacyVoxelEntry> voxels)
        {
            var owned = voxels.Where(v => v.OwnerId is not null && v.Kind is LegacyVoxelKind.Structure or LegacyVoxelKind.HalfVoxel)
                .ToLookup(v => v.OwnerId!.Value, v => v.SourceId);
            var result = new List<LegacyStructure>();
            foreach (var (id, c) in OfTypes(StructureTypes.Keys))
            {
                var kind = StructureTypes[c.TypeName];
                Guard(id, c, "structure", null, () =>
                {
                    var types = All(c, "type").ToArray();
                    string? contribution = null, inherited = null;
                    if (kind != LegacyStructureKind.HalfVoxel)
                    {
                        if (types.Length == 0) throw Missing(c, "type");
                        contribution = ContributionValue(types[0], id, c.TypeName, "type", ContributionSlots[(c.TypeName, "type")], c);
                        if (types.Length > 1) inherited = ContributionValue(types[1], id, c.TypeName, "Structure.type", ContributionSlots[(c.TypeName, "type")], c);
                    }
                    var listener = Ref(c, "stationListener", optional: true);
                    if (listener is int l) Hold(l, id, LegacyListenerReach.StructureFootprint);
                    var structure = new LegacyStructure(id, kind, c.TypeName, contribution, Location(c, "baseLocation"), owned[id].Order().ToArray())
                    {
                        StructureContribution = inherited,
                        SubsidiaryId = Ref(c, "subsidiary", optional: true),
                        ListenerId = listener,
                    };
                    structure = kind switch
                    {
                        LegacyStructureKind.VarHeightBuilding => structure with { Height = (int)Long(c, "height") },
                        LegacyStructureKind.HalfVoxel => structure with { Fore = HalfPart(c, "fore", id), Back = HalfPart(c, "back", id) },
                        LegacyStructureKind.Stadium => structure with { Stadium = Stadium(c, id) },
                        _ => structure,
                    };
                    result.Add(structure);
                });
            }
            return result;
        }

        private LegacyHalfVoxelPart? HalfPart(LegacyClass c, string member, int owner)
        {
            if (Object(c, member, optional: true) is not { } part) return null;
            var id = Ref(c, member)!.Value;
            return new(id, ContributionMember(part, "contrib", id), (int)Long(part, "patternIdx"), (int)Long(part, "colorIdx"), (int)Long(part, "hilightIdx"),
                PlaceSide(Get(part, "placeSide"), part), Direction(part, "frontface"));
        }

        // SOAP writes PlaceSide by name, and it has no measured declaration to translate it.
        private static int PlaceSide(LegacyValue v, LegacyNode at) => v is { Kind: LegacyValueKind.Text, Text: "Fore" } ? 0
            : v is { Kind: LegacyValueKind.Text, Text: "Back" } ? 1 : (int)Long(v, at);

        private LegacyStadiumState Stadium(LegacyClass c, int id)
        {
            var listener = Ref(c, "specialstationListener", optional: true);
            if (listener is int l) Hold(l, id, LegacyListenerReach.AsWritten);
            var future = RefList(c, "futureGames");
            var past = RefList(c, "pastGames");
            var listed = future.Concat(past).ToHashSet();
            var ids = future.Concat(past).Concat(parsedClock!.Entries
                .Where(e => e.Handler.TargetType == "freetrain.world.soccerstadium.Game" && e.Handler.TargetId is not null)
                .Select(e => e.Handler.TargetId!.Value)).Distinct().Order().ToArray();
            var games = new List<LegacyStadiumGame>();
            foreach (var gameId in ids)
            {
                if (!graph.Objects.TryGetValue(gameId, out var node) || node is not LegacyClass game ||
                    game.TypeName != "freetrain.world.soccerstadium.Game")
                    throw new MemberException(c, $"stadium game {gameId} is not a Game");
                if (Ref(game, "stadium") != id)
                {
                    if (listed.Contains(gameId)) throw new MemberException(game, $"game {gameId} belongs to another stadium");
                    continue;
                }
                var opponent = Object(game, "opponent");
                games.Add(new(gameId, id, String(opponent, "name"), (int)Long(opponent, "strength"), (int)Long(opponent, "popularity"),
                    new(Long(Object(game, "date"), "currentTime")), String(game, "_score"), (int)Long(game, "_audience"),
                    (int)Long(game, "_returingAudience")));
            }
            var population = Object(c, "_population", optional: true);
            return new(String(c, "stadiumName"), String(c, "teamName"), (int)Long(c, "_strength"), (int)Long(c, "_popularity"), (int)Long(c, "_maches"),
                (int)Long(c, "_wins"), (int)Long(c, "_draws"), (int)Long(c, "capacity"), future, past,
                Ref(c, "_population", optional: true), listener, Handle(c, "repeatHandler"))
            {
                Games = games,
                Base = population is not null ? (int)Long(population, "_populs") : 10,
                Entering = population is not null ? (int)Long(population, "_enters") : 10,
            };
        }

        private int[] RefList(LegacyClass c, string member) => Object(c, member, optional: true) is { } list
            ? ListItems(list).Where(v => v.Kind == LegacyValueKind.Reference).Select(v => v.ReferenceId).ToArray() : [];

        private List<LegacyConstructionSite> ConstructionSites(List<LegacyVoxelEntry> voxels)
        {
            var owned = voxels.Where(v => v.Kind == LegacyVoxelKind.ConstructionSite).ToLookup(v => v.OwnerId!.Value, v => v.SourceId);
            var result = new List<LegacyConstructionSite>();
            foreach (var (id, c) in OfType(ConstructionSite))
            {
                Guard(id, c, "ConstructionSite", null, () =>
                {
                    var array = Array(c, "voxels");
                    var size = array.Lengths is [var x, var y, var z] ? new LegacyLocation(x, y, z) : throw new MemberException(array, "voxels is not 3-D");
                    var baseLocation = Location(c, "baseLoc");
                    LegacyCompletion? completion = null;
                    if (Find(c, "completionHandler") is { Kind: LegacyValueKind.Reference } h)
                    {
                        var handler = Handlers(h, c).Single();
                        if (handler.TargetId is not int target || graph.Objects[target] is not LegacyClass t || !CompletionTypes.Contains(t.TypeName))
                        {
                            // An unported creator: its target cannot build anything (unknown-placed-type).
                            Omit(id, c.TypeName, LegacyOmissionReason.UnknownPlacedType, $"ConstructionSite.completionHandler → {handler.TargetType}", baseLocation);
                            return;
                        }
                        var slot = Find(t, "contribution") is not null ? "contribution" : "contrib";
                        completion = new(target, t.TypeName, handler.Method, ContributionMember(t, slot, target),
                            Find(t, "loc") is { Kind: LegacyValueKind.Reference } ? Location(t, "loc") : null,
                            Find(t, "height") is { } height ? (int)Long(height, t) : Find(t, "h") is { } hh ? (int)Long(hh, t) : null,
                            Find(t, "owned") is { } o ? Bool(o, t) : null);
                    }
                    // P10-08 amendment: each placed voxel's progress (VoxelImpl.state 0–5, ground 0–6, needsDoor).
                    var cells = owned[id].Order().Select(v => graph.Objects[v] is LegacyClass voxel
                        ? new LegacySiteCell(v, (int)Long(voxel, "state"), (int)Long(voxel, "ground"), Bool(voxel, "needsDoor"))
                        : throw new MemberException(c, "site voxel is not an object")).ToArray();
                    result.Add(new(id, baseLocation, size, (int)Long(c, "uncompletedVoxels"), completion, owned[id].Order().ToArray()) { Cells = cells });
                });
            }
            return result;
        }

        // -------------------------------------------------------------------------------- fleet

        private (List<LegacyTrain>, List<LegacyTrainGroup>) Fleet(LegacyClass root)
        {
            var trains = new List<LegacyTrain>();
            foreach (var (id, c) in OfType(Train))
            {
                Guard(id, c, "Train", null, () =>
                {
                    var cars = new List<LegacyTrainCar>();
                    foreach (var (_, value) in Array(c, "cars").Values.OrderBy(p => p.Key))
                    {
                        var car = Class(value, c);
                        if (car.TypeName != TrainCar) throw new MemberException(car, $"car of type {car.TypeName}");
                        if (Ref(car, "parent") != id) throw new MemberException(car, "car of another train");
                        cars.Add(new(value.ReferenceId, ContributionMember(car, "type", value.ReferenceId), (int)Long(car, "index"), CarState(Find(car, "_state"), car)!));
                    }
                    var state = (int)Long(c, "__state");
                    LegacyTime? bought = Object(c, "boughtThisTrain", optional: true) is { } time ? new(Long(time, "currentTime")) : null;
                    trains.Add(new(id, ContributionMember(c, "type", id), String(c, "name") ?? "", cars, state, EnumName("freetrain.world.rail.Train+State", state),
                        bought, (int)Long(c, "stopCallCount"), (int)Long(c, "moveCount"), Bool(c, "_forwarding"), Bool(c, "isReversed"), (int)Long(c, "_passenger"),
                        CarState(Find(c, "passengerSourceState"), c), ControllerRef(Find(c, "controller"), c), Ref(c, "_ownerGroup")));
                });
            }
            var groups = new List<LegacyTrainGroup>();
            foreach (var (id, c) in OfType(TrainGroup))
                groups.Add(new(id, String(c, "name") ?? "", Ref(c, "_ownerGroup"), ControllerRef(Find(c, "controller"), c),
                    CollectionItems(Object(c, "items")).Where(v => v.Kind == LegacyValueKind.Reference).Select(v => v.ReferenceId)
                        .Where(i => !omitted.Contains(i)).ToArray()));
            return (trains, groups);
        }

        private LegacyCarState? CarState(LegacyValue? value, LegacyNode at)
        {
            if (value is not { Kind: LegacyValueKind.Reference } v) return null;
            var c = Class(v, at);
            return c.TypeName switch
            {
                "freetrain.world.CarState+Unplaced" => new(LegacyCarStateKind.Unplaced, null, null, null),
                "freetrain.world.CarState+Inside" => new(LegacyCarStateKind.Inside, Location(c, "location"), Direction(c, "direction"), null),
                "freetrain.world.CarState+Outside" => new(LegacyCarStateKind.Outside, Location(c, "location"), Direction(c, "direction"), (int)Long(c, "timeLeft")),
                _ => throw new MemberException(c, $"car state {c.TypeName}"),
            };
        }

        private LegacyControllerRef? ControllerRef(LegacyValue? value, LegacyNode at)
        {
            if (value is not { Kind: LegacyValueKind.Reference } v) return null;
            var c = Class(v, at);
            return c.TypeName switch
            {
                SimpleController => new(LegacyControllerKind.Simple, null),
                DelegationController => new(LegacyControllerKind.Delegation, null),
                Tat => new(LegacyControllerKind.Tat, v.ReferenceId),
                Manual => new(LegacyControllerKind.Manual, v.ReferenceId),
                _ => new(LegacyControllerKind.Unknown, v.ReferenceId),
            };
        }

        private List<LegacyTrainController> Controllers(LegacyClass root)
        {
            var result = new List<LegacyTrainController>();
            foreach (var value in CollectionItems(Object(root, "trainControllers")))
            {
                if (value.Kind != LegacyValueKind.Reference) continue;
                var id = value.ReferenceId;
                var c = Class(value, root);
                var kind = ControllerRef(value, root)!.Kind;
                if (kind is LegacyControllerKind.Unknown or LegacyControllerKind.Simple or LegacyControllerKind.Delegation)
                {
                    if (kind == LegacyControllerKind.Unknown) Omit(id, c.TypeName, LegacyOmissionReason.UnknownPlacedType, "World.trainControllers", null);
                    continue;
                }
                Guard(id, c, "World.trainControllers", null, () =>
                {
                    if (kind == LegacyControllerKind.Manual)
                    {
                        result.Add(new(id, kind, c.TypeName, Find(c, "name")?.String, ContributionMember(c, "parent", id), [], []));
                        return;
                    }
                    var junctions = new List<LegacyTatJunction>();
                    foreach (var (key, junction) in HashtableEntries(Object(c, "junctions")))
                    {
                        var j = Class(junction, c);
                        junctions.Add(new(junction.ReferenceId, Location(key, c), (int)Long(j, "defaultRoute"),
                            Rules(Object(j, "advancedRules"), "route")));
                    }
                    var handlers = new List<LegacyTatStationHandler>();
                    foreach (var (key, handler) in HashtableEntries(Object(c, "stations")))
                    {
                        var h = Class(handler, c);
                        var location = Location(key, c);
                        if (!TatHandlerTypes.TryGetValue(h.TypeName, out var hk))
                        {
                            Omit(handler.ReferenceId, h.TypeName, LegacyOmissionReason.UnknownPlacedType, "TATTrainController.stations", location);
                            continue;
                        }
                        var mapped = new LegacyTatStationHandler(handler.ReferenceId, location, hk, h.TypeName);
                        handlers.Add(hk switch
                        {
                            LegacyTatHandlerKind.FixedDuration => mapped with { DurationMinutes = Long(Object(h, "duration"), "totalMinutes"), TurnAround = Bool(h, "turnAround") },
                            LegacyTatHandlerKind.OnceADay => mapped with { Minutes = (int)Long(h, "minutes"), TurnAround = Bool(h, "turnAround") },
                            LegacyTatHandlerKind.Advanced => mapped with
                            {
                                MinimumStopMinutes = Long(Object(h, "MIN_STOP_TIME"), "totalMinutes"), Rules = Rules(Object(h, "rules"), "action"),
                            },
                            _ => mapped,
                        });
                    }
                    result.Add(new(id, kind, c.TypeName, String(c, "name"), null, junctions, handlers));
                });
            }
            return result;
        }

        private List<LegacyTatRule> Rules(LegacyClass collection, string member) => CollectionItems(collection)
            .Where(v => v.Kind == LegacyValueKind.Reference).Select(v =>
            {
                var r = Class(v, collection);
                return new LegacyTatRule(v.ReferenceId, new((int)Long(r, "month"), (int)Long(r, "day"), (int)Long(r, "dayOfWeek"), (int)Long(r, "hour"),
                    (int)Long(r, "minutes")), (int)Long(r, member));
            }).ToList();

        // -------------------------------------------------------------------------------- clock

        private LegacyClock Clock(LegacyClass clock)
        {
            var queue = Object(clock, "queue");
            var core = Object(queue, "core");
            var size = (int)Long(core, "_size");
            var keys = Array(core, "keys");
            var entries = new List<LegacyClockEntry>();
            for (var i = 0; i < size; i++)
            {
                var value = keys.Values.TryGetValue(i, out var k) ? k : LegacyValue.Null;
                var entry = Class(value, keys);
                var handler = Handlers(Get(entry, "value"), entry).Single();
                var target = handler.TargetId is int t ? graph.Objects[t] as LegacyClass : null;
                var kind = target?.TypeName == RepeatedTimer ? LegacyClockHandlerKind.Repeated
                    : ReviewedOneShots.Contains((handler.DeclaringType, handler.Method)) ? LegacyClockHandlerKind.OneShot
                    : LegacyClockHandlerKind.Unreviewed;
                entries.Add(new(value.ReferenceId, new(Long(entry, "priority")), (int)Long(entry, "id"), kind, handler,
                    kind == LegacyClockHandlerKind.Repeated ? handler.TargetId : null));
            }
            // SortedList order is Entry.CompareTo: priority, then id (signed Int32 subtraction).
            for (var i = 1; i < entries.Count; i++)
                if ((entries[i - 1].Due.Minutes, entries[i - 1].InsertionId).CompareTo((entries[i].Due.Minutes, entries[i].InsertionId)) >= 0)
                    throw Error(InvalidMember, keys, $"clock queue out of order at {i}");
            var timers = OfType(RepeatedTimer).Select(p =>
            {
                var handler = Handlers(Get(p.Node, "handler"), p.Node).Single();
                var interval = Long(Object(p.Node, "interval"), "totalMinutes");
                var reviewed = ReviewedRepeated.TryGetValue((handler.DeclaringType, handler.Method), out var expected) && expected == interval;
                return new LegacyRepeatedTimer(p.Id, handler, interval, reviewed);
            }).ToArray();
            return new(new(Long(clock, "currentTime")), (int)Long(queue, "idGen"), entries, timers);
        }

        /// <summary>A <c>DelegateSerializationHolder</c>: one entry per multicast target, in invocation
        /// order. Each entry names the holder member that holds its target.</summary>
        private List<LegacyHandler> Handlers(LegacyValue value, LegacyNode at)
        {
            var holder = Class(value, at);
            if (holder.TypeName != Holder) throw new MemberException(holder, $"{holder.TypeName} is not a delegate");
            var result = new List<LegacyHandler>();
            var entry = Object(holder, "Delegate", optional: true);
            for (var depth = 0; entry is not null && depth < 1024; depth++)
            {
                var targetName = String(entry, "target");
                var target = targetName is null ? null : Find(holder, targetName);
                int? targetId = target is { Kind: LegacyValueKind.Reference } r ? r.ReferenceId : null;
                result.Add(new(targetId, targetId is int id && graph.Objects[id] is LegacyClass tc ? tc.TypeName : null,
                    String(entry, "targetTypeName") ?? "", String(entry, "methodName") ?? ""));
                entry = Object(entry, "delegateEntry", optional: true);
            }
            if (result.Count == 0) throw new MemberException(holder, "delegate without entries");
            return result;
        }

        /// <summary>A returned repeat handle: a delegate to its <c>RepeatedTimer.onClock</c>.</summary>
        private LegacyTimerHandle? Handle(LegacyClass c, string member)
        {
            if (Find(c, member) is not { Kind: LegacyValueKind.Reference } value) return null;
            var handler = Handlers(value, c).Single();
            if (handler.TargetType != RepeatedTimer || handler.Method != "onClock")
                throw new MemberException(c, $"{member} targets {handler.TargetType}.{handler.Method}, not a repeated timer");
            return new(handler.TargetId!.Value);
        }

        // -------------------------------------------------------------------------------- development and economy

        private LegacyDevelopment Development(LegacyClass root)
        {
            var dev = Object(root, "devalgo");
            var devId = Ref(root, "devalgo")!.Value;
            var ulvs = new List<LegacyUlv>();
            foreach (var (key, value) in HashtableEntries(Object(dev, "ULVs")))
            {
                if (value.IsNull) continue; // ULV.create's "nothing to value here"
                var u = Class(value, dev);
                LegacyLocation? location = key.Kind == LegacyValueKind.Reference && graph.Objects[key.ReferenceId] is LegacyClass k && Find(k, "x") is not null
                    ? Location(key, dev) : null;
                ulvs.Add(new(value.ReferenceId, location, Long(u, "landValue"), Long(u, "entityValue")));
            }
            var plans = new List<LegacySearchPlan>();
            foreach (var (key, value) in HashtableEntries(Object(dev, "stationPlans")))
            {
                var p = Class(value, dev);
                plans.Add(new(value.ReferenceId, Ref(p, "target"), Double(p, "strength"), (int)Long(p, "vie"), (int)Long(p, "phase"), Ints(p, "work"),
                    Location(p, "scaning"), (int)Long(p, "finalPrice"), Plan(p)));
            }
            return new(devId, ulvs, plans.OrderBy(p => p.SourceId).ToArray());
        }

        private LegacyPlan? Plan(LegacyClass search)
        {
            if (Object(search, "plan", optional: true) is not { } plan) return null;
            var id = Ref(search, "plan")!.Value;
            if (!PlanTypes.Contains(plan.TypeName))
            {
                Omit(id, plan.TypeName, LegacyOmissionReason.UnknownPlacedType, "SearchPlan.plan", null);
                return null;
            }
            LegacyPlan? result = null;
            Guard(id, plan, "SearchPlan.plan", null, () => result = new(id, plan.TypeName, ContributionMember(plan, "contrib", id),
                Find(plan, "loc") is { Kind: LegacyValueKind.Reference } ? Location(plan, "loc") : null, Find(plan, "h") is { } h ? (int)Long(h, plan) : null));
            return result;
        }

        private LegacyLandValue LandValue(LegacyClass c)
        {
            var q = Array(c, "q");
            return new(Ref(world.WorldRoot, "landValue")!.Value, (int)Long(c, "H"), (int)Long(c, "V"), q.Lengths[0], q.Lengths.Count > 1 ? q.Lengths[1] : 1,
                Floats(q), Floats(Array(c, "back")), Floats(Array(c, "rho")));
        }

        private LegacyAccount Account(LegacyClass c)
        {
            var debts = new List<LegacyDebt>();
            foreach (var id in SetMembers(Object(c, "debts")))
            {
                var d = (LegacyClass)graph.Objects[id];
                Guard(id, d, "AccountManager.debts", null, () => debts.Add(new(id, Long(d, "amount"), Time(d, "due"), ContributionMember(d, "genre", id))));
            }
            return new(Long(c, "_liquidAssets"), Long(c, "_totalDebts"), debts);
        }

        private (List<LegacyTransactionHistory>, List<LegacySubsidiaryMarket>, LegacyBank?, LegacyStockMarket?, LegacySpeedLimit?, LegacySignalLinks?) OtherObjects(LegacyClass root)
        {
            var histories = new List<LegacyTransactionHistory>();
            var markets = new List<LegacySubsidiaryMarket>();
            LegacyBank? bank = null;
            LegacyStockMarket? stock = null;
            LegacySpeedLimit? speed = null;
            LegacySignalLinks? links = null;
            LegacyRandomState? random = null;
            int? module = null;
            LegacyClass? economy = null;
            int economyId = 0;
            var table = Object(root, "otherObjects");
            foreach (var (key, value) in HashtableEntries(table))
            {
                if (value.Kind != LegacyValueKind.Reference) continue;
                var v = Class(value, table);
                var id = value.ReferenceId;
                switch (v.TypeName)
                {
                    case "freetrain.world.accounting.TransactionHistory":
                        // Keyed by the genre contribution (account-genre-history).
                        var genre = ContributionValue(key, id, "freetrain.world.World", "otherObjects", "account-genre-history", table);
                        histories.Add(new(id, genre, Recorder(Object(v, "sales")) with { SourceId = Ref(v, "sales")!.Value },
                            Recorder(Object(v, "expenditures")) with { SourceId = Ref(v, "expenditures")!.Value }));
                        break;
                    case "freetrain.world.subsidiaries.SubsidiaryMarket":
                        markets.Add(new(id, key.String ?? "", SetMembers(Object(v, "onSale"))));
                        break;
                    case "freetrain.views.bank.BankModule":
                        bank = Bank(id, v);
                        break;
                    case "freetrain.finance.stock.Economy":
                        (economy, economyId) = (v, id);
                        break;
                    case "freetrain.finance.stock.RandomEx":
                        random = new(id, (int)Long(v, "inext"), (int)Long(v, "inextp"), Ints(v, "SeedArray"));
                        break;
                    case "freetrain.finance.stock.StockCompanyModule":
                        module = id;
                        break;
                    case "freetrain.world.rail.SpeedLimit":
                        speed = new(id, Locations(v, "lowSpeedLimit"), Locations(v, "mediumSpeedLimit"), Locations(v, "fastSpeedLimit"));
                        break;
                    case Rail + "signal.passmonitor.RelationHolder":
                        // The field is "relationlist" in the test build of 2008 and "relations" in the plugin of 2010.
                        links = new(id, ListItems(Object(v, Find(v, "relationlist") is null ? "relations" : "relationlist")).Select(item =>
                        {
                            var relation = Class(item, v);
                            return (Ref(relation, "signal") ?? 0, Ref(relation, "point") ?? 0);
                        }).ToArray());
                        break;
                    case "freetrain.world.development.LandValue":
                        break; // the same object as World.landValue
                    default:
                        // A plugin of a FreeTrain Ex save (P10-03 refuses unknown types in ExAV saves).
                        Omit(id, v.TypeName, LegacyOmissionReason.UnknownPlacedType, "World.otherObjects", null);
                        break;
                }
            }
            if (economy is not null) stock = Stock(economyId, economy, random, module);
            return (histories.OrderBy(h => h.SourceId).ToList(), markets.OrderBy(m => m.SourceId).ToList(), bank, stock, speed, links);
        }

        private LegacyLocation[] Locations(LegacyClass c, string member) =>
            ListItems(Object(c, member)).Select(v => Location(v, c)).ToArray();

        private LegacyRecorder Recorder(LegacyClass r) => new(Long(r, "_dayTotal"), Long(r, "_monthTotal"), Long(r, "_yearTotal"),
            Long(r, "_yesterdayTotal"), Long(r, "_lastmonthTotal"), Long(r, "_lastyearTotal"), Longs(r, "_dayAgoTotal"), Longs(r, "_monthAgoTotal"));

        private LegacyBank Bank(int id, LegacyClass c)
        {
            List<LegacyBankInstrument> Instruments(string member, LegacyBankInstrumentKind kind)
            {
                var result = new List<LegacyBankInstrument>();
                foreach (var i in SetMembers(Object(c, member)))
                {
                    var a = (LegacyClass)graph.Objects[i];
                    Guard(i, a, "BankModule." + member, null, () =>
                    {
                        var unit = Find(a, "h_unit") is { Kind: LegacyValueKind.Reference } h ? Handlers(h, a).Single() : null;
                        var instrument = new LegacyBankInstrument(i, kind, a.TypeName, ContributionMember(a, "genre", i), Long(a, "_corpus"), Double(a, "_interest"),
                            Time(a, "_due"), Time(a, "_begining"), Duration(a, "_totalPeriod"), Duration(a, "_unitPeriod"), Time(a, "_lastUnitTime"),
                            Bool(a, "canceled"), unit, Handle(a, "repeatHandler"));
                        result.Add(kind == LegacyBankInstrumentKind.Loan
                            ? instrument with { InterestFixed = Long(a, "_interestFixedEx") }
                            : instrument with { AutoContinue = Bool(a, "auto_continue"), MinimumInterestRate = Double(a, "minInterestRate") });
                    });
                }
                return result;
            }
            return new(id, Long(c, "_totalDebt"), Long(c, "_totalDeposit"), Instruments("debts", LegacyBankInstrumentKind.Loan),
                Instruments("deposits", LegacyBankInstrumentKind.Deposit));
        }

        private LegacyStockMarket Stock(int id, LegacyClass economy, LegacyRandomState? random, int? module)
        {
            var companies = new List<LegacyCompany>();
            foreach (var (_, value) in HashtableEntries(Object(Object(economy, "_companies"), "hash")))
            {
                var c = Class(value, economy);
                var data = Object(c, "stockData");
                var log = Object(data, "log");
                companies.Add(new(value.ReferenceId, String(c, "id") ?? "", String(c, "_name") ?? "", String(c, "_type") ?? "",
                    new(Long(data, "moneySpend"), (int)Long(data, "_numTotal"), (int)Long(data, "_numInMarket"), (int)Long(data, "_numOwn"),
                        Double(data, "_dividendU"), (int)Long(data, "_currentPriceU"), Price(Object(data, "sp_today")),
                        ListItems(Object(log, "dayly")).Select(v => Price(Class(v, log))).ToArray(),
                        ListItems(Object(log, "monthly")).Select(v => Price(Class(v, log))).ToArray(), (int)Long(log, "_datacounts")),
                    Trend(Object(c, "_trend")), Long(c, "_capital"), Long(c, "_salesIdeal"), (int)Long(c, "_brand"), (int)Long(c, "_marketing"),
                    (int)Long(c, "_quality"), (int)Long(c, "_rationality"), (int)Long(c, "_development")));
            }
            var types = new List<LegacyBusinessType>();
            foreach (var (_, value) in HashtableEntries(Object(Object(economy, "_businessTypes"), "hash")))
            {
                var t = Class(value, economy);
                types.Add(new(value.ReferenceId, String(t, "id") ?? "", String(t, "_name") ?? "", Trend(Object(t, "_trend")))
                    { MarketScale = Long(t, "_mkt_scale") });
            }
            // EventManager.nextX_Day (long[8]): the next firing day per event frequency (P10-08 amendment).
            var events = Object(economy, "_events", optional: true);
            return new(id, Ref(economy, "_events"), Trend(Object(economy, "businessTrend")), (int)Long(economy, "phase1"), (int)Long(economy, "phase2"),
                companies.OrderBy(c => c.SourceId).ToArray(), types.OrderBy(t => t.SourceId).ToArray(), random,
                Handle(economy, "repeatHandlerMajorUpdateEvent"), Handle(economy, "repeatHandlerMinorUpdateEvent"), module)
            { NextEventDays = events is null ? [] : Longs(events, "nextX_Day") };

            static LegacyStockPrice Price(LegacyClass p) => new((int)Long(p, "_low"), (int)Long(p, "_high"), (int)Long(p, "_start"), (int)Long(p, "_end"));
        }

        private static LegacyTrend Trend(LegacyClass t) => new((int)Long(t, "currentLevel"), (int)Long(t, "turningLevel"), (int)Long(t, "targetLevel"),
            Double(t, "attenuation"), Double(t, "velocity"), Double(t, "acceleration"), (int)Long(t, "_steps"));

        private LegacyTime? Time(LegacyClass c, string member) =>
            Object(c, member, optional: true) is { } t ? new(Long(t, "currentTime")) : null;

        private long? Duration(LegacyClass c, string member) =>
            Object(c, member, optional: true) is { } t ? Long(t, "totalMinutes") : null;

        // -------------------------------------------------------------------------------- dropped state

        private LegacyDroppedState Dropped(LegacyClass root)
        {
            // Graph 1, BGMContribution[1] (World.save): a contribution reference, a temporary BGM
            // (BGMManager+TempBGMContribution, a local file name: never opened) or null.
            string? bgm = null, file = null;
            if (world.Bgm.Root is LegacyArray a && a.Values.TryGetValue(0, out var element) && element.Kind == LegacyValueKind.Reference &&
                world.Bgm.Objects[element.ReferenceId] is LegacyClass b)
            {
                if (b.TypeName == Contribution) bgm = b.Values("id").FirstOrDefault().String;
                else file = b.Members.Select(m => m.Value.String).FirstOrDefault(s => s is not null) ?? b.TypeName;
            }
            int? night = Object(root, "viewOptions", optional: true) is { } view && Find(view, "_nightSpriteMode") is { } mode ? (int)Long(mode, view) : null;
            var listeners = Find(root, "onVoxelChanged") is { Kind: LegacyValueKind.Reference } changed ? Handlers(changed, root).Count : 0;
            return new(bgm, file, night, listeners);
        }

        // -------------------------------------------------------------------------------- contributions

        private string? ContributionMember(LegacyClass c, string member, int holder) =>
            ContributionValue(Find(c, member) ?? throw Missing(c, member), holder, c.TypeName, member,
                ContributionSlots.TryGetValue((c.TypeName, member), out var family) ? family : throw new InvalidOperationException($"unclaimed slot {c.TypeName}.{member}"), c);

        /// <summary>Reads a contribution reference and records it under its family.</summary>
        private string? ContributionValue(LegacyValue value, int holder, string holderType, string slot, string family, LegacyNode at)
        {
            var id = ContributionId(value, at);
            if (id is not null) contributions.Add(new(holder, holderType, slot, family, id));
            return id;
        }

        private string? ContributionId(LegacyValue value, LegacyNode at)
        {
            if (value.IsNull) return null;
            var c = Class(value, at);
            if (c.TypeName != Contribution) throw new MemberException(c, $"{c.TypeName} is not a contribution reference");
            return String(c, "id") ?? throw Missing(c, "id");
        }

        // -------------------------------------------------------------------------------- graph access

        private static LegacySaveFormatException Error(string code, LegacyNode at, string detail) => new(code, at.Offset, at.Line, at.Column, detail);
        private static MemberException Missing(LegacyClass c, string member) => new(c, $"{c.TypeName}.{member} is missing");

        /// <summary>Members named <paramref name="name"/>, or an inherited private field written as
        /// <c>Base+name</c>, in written order.</summary>
        private static IEnumerable<LegacyValue> All(LegacyClass c, string name) => c.Members.Where(m => Named(m.Name, name)).Select(m => m.Value);

        private static LegacyValue? Find(LegacyClass c, string name)
        {
            foreach (var m in c.Members)
                if (Named(m.Name, name)) return m.Value;
            return null;
        }

        private static bool Named(string member, string name) => member == name ||
            (member.Length > name.Length + 1 && member[^(name.Length + 1)] == '+' && member.EndsWith(name, StringComparison.Ordinal));

        private static LegacyValue Get(LegacyClass c, string name) => Find(c, name) ?? throw Missing(c, name);

        private LegacyClass Class(LegacyValue value, LegacyNode at) =>
            value.Kind == LegacyValueKind.Reference && graph.Objects.TryGetValue(value.ReferenceId, out var node) && node is LegacyClass c
                ? c : throw new MemberException(at, $"expected an object, found {value}");

        private LegacyClass Object(LegacyClass c, string name) => Class(Get(c, name), c);

        private LegacyClass? Object(LegacyClass c, string name, bool optional) =>
            Find(c, name) is { Kind: LegacyValueKind.Reference } v ? Class(v, c) : optional ? null : throw Missing(c, name);

        private static int? Ref(LegacyClass c, string name, bool optional = true) =>
            Find(c, name) is { Kind: LegacyValueKind.Reference } v ? v.ReferenceId : optional ? null : throw Missing(c, name);

        private LegacyArray Array(LegacyClass c, string name) =>
            Get(c, name) is { Kind: LegacyValueKind.Reference } v && graph.Objects[v.ReferenceId] is LegacyArray a ? a : throw new MemberException(c, $"{c.TypeName}.{name} is not an array");

        private static long Long(LegacyClass c, string name) => Long(Get(c, name), c);

        /// <summary>A number: a typed primitive or enum, or SOAP text of a source-derived type.</summary>
        private static long Long(LegacyValue v, LegacyNode at) => v.Kind switch
        {
            LegacyValueKind.Primitive when v.Text is null => v.PrimitiveType switch
            {
                LegacyPrimitiveType.Boolean or LegacyPrimitiveType.Byte or LegacyPrimitiveType.UInt16 or LegacyPrimitiveType.UInt32 => (long)v.Bits,
                LegacyPrimitiveType.Int16 => (short)v.Bits,
                LegacyPrimitiveType.Single or LegacyPrimitiveType.Double => throw new MemberException(at, $"{v} is not an integer"),
                _ => v.Int64,
            },
            LegacyValueKind.Enum => v.Int64,
            LegacyValueKind.Text when long.TryParse(v.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) => n,
            _ => throw new MemberException(at, $"expected a number, found {v}"),
        };

        private static double Double(LegacyClass c, string name)
        {
            var v = Get(c, name);
            return v.Kind switch
            {
                LegacyValueKind.Primitive when v.PrimitiveType is LegacyPrimitiveType.Double or LegacyPrimitiveType.Single && v.Text is null => v.Double,
                LegacyValueKind.Text when double.TryParse(v.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
                _ => Long(v, c),
            };
        }

        private static bool Bool(LegacyClass c, string name) => Bool(Get(c, name), c);

        private static bool Bool(LegacyValue v, LegacyNode at) => v.Kind == LegacyValueKind.Text
            ? v.Text!.Trim().ToLowerInvariant() switch { "true" or "1" => true, "false" or "0" => false, _ => throw new MemberException(at, $"'{v.Text}' is not a boolean") }
            : Long(v, at) != 0;

        private static string? String(LegacyClass c, string name) => Find(c, name) is { } v
            ? v.IsNull ? null : v.String ?? (v.Kind == LegacyValueKind.Text ? v.Text : throw new MemberException(c, $"{c.TypeName}.{name} is not a string"))
            : throw Missing(c, name);

        private LegacyLocation Location(LegacyClass c, string name) => Location(Get(c, name), c);

        private LegacyLocation Location(LegacyValue v, LegacyNode at)
        {
            var l = Class(v, at);
            return new((int)Long(l, "x"), (int)Long(l, "y"), (int)Long(l, "z"));
        }

        private LegacyDirection Direction(LegacyClass c, string name)
        {
            var d = Object(c, name);
            var index = (int)Long(d, "index");
            return index is >= 0 and < 8 ? new(index) : throw Error(InvalidDirection, d, $"{c.TypeName}.{name}: direction {index}");
        }

        private string EnumName(string type, long value) =>
            LegacyProfileTable.Default.Enums.TryGetValue(type, out var e) && e.Members.FirstOrDefault(m => m.Value == value) is { Name: not null } m ? m.Name : value.ToString(CultureInfo.InvariantCulture);

        private byte[] Bytes(LegacyClass c, string name) => Array(c, name).PrimitiveData ?? throw new MemberException(c, $"{c.TypeName}.{name} is not a primitive array");

        private int[] Ints(LegacyClass c, string name)
        {
            var data = Bytes(c, name);
            var result = new int[data.Length / 4];
            for (var i = 0; i < result.Length; i++) result[i] = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i * 4));
            return result;
        }

        private long[] Longs(LegacyClass c, string name)
        {
            if (Find(c, name) is not { Kind: LegacyValueKind.Reference }) return [];
            var data = Bytes(c, name);
            var result = new long[data.Length / 8];
            for (var i = 0; i < result.Length; i++) result[i] = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(i * 8));
            return result;
        }

        private static float[] Floats(LegacyArray a)
        {
            var data = a.PrimitiveData ?? throw new MemberException(a, "not a primitive array");
            var result = new float[data.Length / 4];
            for (var i = 0; i < result.Length; i++) result[i] = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(i * 4));
            return result;
        }

        /// <summary>An <c>ArrayList</c>'s first <c>_size</c> items (nulls included).</summary>
        private IEnumerable<LegacyValue> ListItems(LegacyClass list)
        {
            var size = (int)Long(list, "_size");
            var items = Array(list, "_items");
            for (var i = 0; i < size; i++) yield return items.Values.TryGetValue(i, out var v) ? v : LegacyValue.Null;
        }

        /// <summary>A <c>CollectionBase</c>'s items. .NET 1.1 makes its list on first use, so an unused one is null.</summary>
        private IEnumerable<LegacyValue> CollectionItems(LegacyClass collection) =>
            Object(collection, "list", optional: Get(collection, "list").IsNull) is { } list ? ListItems(list) : [];

        /// <summary>A <c>Hashtable</c>'s entries in bucket order, null keys skipped.</summary>
        private IEnumerable<(LegacyValue Key, LegacyValue Value)> HashtableEntries(LegacyClass table)
        {
            var keys = Array(table, "Keys");
            var values = Array(table, "Values");
            for (var i = 0; i < keys.Count; i++)
                if (keys.Values.TryGetValue(i, out var k) && !k.IsNull)
                    yield return (k, values.Values.TryGetValue(i, out var v) ? v : LegacyValue.Null);
        }

        /// <summary>A <c>freetrain.util.Set</c>'s members: the keys of its <c>core</c> Hashtable.</summary>
        private int[] SetMembers(LegacyClass set) => HashtableEntries(Object(set, "core")).Where(e => e.Key.Kind == LegacyValueKind.Reference)
            .Select(e => e.Key.ReferenceId).Order().ToArray();
    }
}
