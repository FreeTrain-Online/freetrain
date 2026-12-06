namespace FreeTrain.Online.Simulation;

// Detached publication unit for P4 tools. P4-05 owns session FIFO, clock/random,
// mode, authorization, save/wire and dispatch. A caller publishes only this result.
public sealed class MixedConstructionState
{
    public MixedWorld World { get; }
    public ConstructionAccounts Accounts { get; }
    public MixedConstructionState(MixedWorld world, ConstructionAccounts? accounts = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        Accounts = accounts ?? new(); World = world;
        var latest = Accounts.Transactions.IsEmpty ? Accounts.Baseline?.Last : Accounts.Transactions[^1];
        if (latest != null && latest.WorldRevision > world.Revision)
            throw new ArgumentException("Booking is newer than geometry.");
    }

    // Candidate geometry and every ordered spend validate before anything can be
    // published. Rejection preserves terrain, railway, allocator AND accounts.
    // No construction-mode argument: authoring does not waive source charges.
    public MixedConstructionState Replace(long expectedRevision, TerrainWorld terrain, SpatialState spatial,
        IEnumerable<RailwayVoxel> voxels, IEnumerable<SlopeOwnership> slopes,
        ConstructionBooking booking, GameTime time, string operation, SpeedLimits? speedLimits = null, FleetGraph? fleet = null,
        StationGraph? stations = null, CityGraph? city = null, IEnumerable<Location>? roadNotifications = null,
        EconomyGraph? economy = null)
    {
        var candidate = World.Replace(expectedRevision,terrain,spatial,voxels,slopes,speedLimits,fleet,stations,city,roadNotifications,economy);
        var accounts = Accounts.Book(booking,candidate.Revision,time,operation);
        return new(candidate,accounts);
    }

    // P8-03 detached economy successor: geometry, railway, fleet, stations and
    // city are carried unchanged; the economy and every ordered spend/earn call
    // validate before anything is returned, so rejection preserves world AND accounts.
    public MixedConstructionState ReplaceEconomy(long expectedRevision, EconomyGraph economy,
        IEnumerable<AccountCall> calls, GameTime time, string operation)
    {
        ArgumentNullException.ThrowIfNull(economy);
        // P8-17: a stadium's special listener carries PopulationImpl populs/enters;
        // a game-day phase that changes them updates it in the same successor.
        var (stations, spatial, city) = StadiumListeners.Sync(World, economy);
        var candidate = World.Replace(expectedRevision,World.Terrain,spatial ?? World.Spatial.Capture(),World.Voxels,World.Slopes,
            World.SpeedLimits,stations:stations,city:city,economy:economy);
        return new(candidate,Accounts.Post(calls,candidate.Revision,time,operation));
    }
}
