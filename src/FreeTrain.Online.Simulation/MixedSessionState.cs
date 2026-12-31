using System.Collections.Immutable;
using System.Globalization;

namespace FreeTrain.Online.Simulation;

// The dispatcher is trusted domain code, retained on detached copies. It returns
// one atomic result and its next one-shot delay; no delegate enters durable state.
// The production dispatcher supplies Inside movement; tests may bind a controlled dispatcher.
public sealed record TrainCallbackResult(MixedConstructionState Candidate, long? NextDelay)
{
    public ImmutableArray<StationPassengerEffect> PassengerEffects { get; init; } = [];
    public ImmutableArray<DepartureBellIntent> DepartureBells { get; init; } = [];
}
public delegate TrainCallbackResult TrainCallback(MixedSessionState session, long trainId);

// One world-local scheduler/random bank surrounds immutable geometry/fleet/accounts.
public sealed class MixedSessionState
{
    // Every committed state keeps a bounded journal. Candidates are validated
    // against the committed predecessor first; only then do old entries fold.
    public MixedConstructionState Construction { get => construction; private set => construction = Compact(value); }
    private MixedConstructionState construction = null!;
    private static MixedConstructionState Compact(MixedConstructionState state)
    {
        var accounts = state.Accounts.Compact();
        return ReferenceEquals(accounts,state.Accounts) ? state : new(state.World,accounts);
    }
    public MixedWorld World => Construction.World;
    public FleetGraph? Fleet => World.Fleet;
    public TerrainProvenance Provenance { get; }
    public bool ConstructionMode { get; }
    public Clock Clock { get; private set; }
    public RandomStreams Random { get; private set; }
    // Not ExAV (owner request, 25 December 2026): the bell of platforms without one
    // of their own. Null is the standard bell, as in ExAV and in every older save.
    public DefinitionReference? DefaultBell { get; }
    // STRETCH-WEATHER: shared seasonal weather state, active on every live world.
    public WeatherState Weather { get; private set; }
    public bool Paused { get; private set; }
    public long Revision { get; private set; }
    // Last successful minute only; absent from saves, snapshots and Freeze.
    // Failed minutes retain the previous publication and expose no new effects.
    public ImmutableArray<StationPassengerEffect> PassengerEffects { get; private set; } = [];
    public ImmutableArray<DepartureBellIntent> DepartureBells { get; private set; } = [];
    // ECON-D016 notifications of the last successful minute (P8-04 Notices),
    // derived by comparing its committed economies; never state or saved.
    public ImmutableArray<EconomyNotice> EconomyNotices { get; private set; } = [];
    public void ReviseSession() => Revision = checked(Revision + 1);
    private readonly TrainCallback trainCallback;
    private readonly StationCallback stationCallback;
    public CityScheduledCallback? CityDispatcher { get; }
    // Optional trusted consumer tried before the built-in economy rules (tests).
    // A handler no consumer or rule accepts fails the minute.
    public EconomyScheduledCallback? EconomyDispatcher { get; }
    public Func<MixedWorld,CityStructure,long> CityLandValue { get; }
    public TrainCallback TrainDispatcher => trainCallback;
    public StationCallback StationDispatcher => stationCallback;
    public bool CanAdvance => Clock.Time.AbsoluteMinute < GameTime.MaximumMinute && Revision < long.MaxValue;
    public static string TrainHandler(long trainId) => "train/" + trainId.ToString(CultureInfo.InvariantCulture);
    private IReadOnlyDictionary<string, Action> Bindings(MixedWorld world, bool dispatch = true)
    {
        var result = StationaryConstruction.Bindings(world, dispatch ? TickConstruction : null).ToDictionary();
        foreach (var t in world.Fleet?.Trains ?? [])
            if (t.State != TrainOperationalState.Unplaced)
                result.Add(TrainHandler(t.Id), () => { if (dispatch) TickTrain(t.Id); });
        foreach (var timer in StationLifecycle.Timers(world.Stations))
            result.Add(timer.HandlerId, () => { if (dispatch) TickStation(timer.HandlerId); });
        foreach (var timer in world.City?.Callbacks ?? [])
        {
            var handler=timer.HandlerId;
            // Dispatching clocks resolve construction cells (Resolver) without a
            // closure per cell; the inert key set still lists every handler.
            if(dispatch && CityHandlers.IsConstruction(handler)) continue;
            result.Add(handler,()=> { if(dispatch) TickCity(handler); });
        }
        // P8-04: every economy callback binds to the economy dispatcher.
        foreach (var timer in world.Economy?.Callbacks ?? [])
        {
            var handler=timer.HandlerId;
            result.Add(handler,()=> { if(dispatch) TickEconomy(handler); });
        }
        // A world awaiting its stock market (ECON-D037) gains it at the start of
        // the next advanced minute; bind its two update handlers before that minute.
        if (NeedsStocks(world))
        {
            result.Add(EconomyHandlers.StockMajor,()=> { if(dispatch) TickEconomy(EconomyHandlers.StockMajor); });
            result.Add(EconomyHandlers.StockMinor,()=> { if(dispatch) TickEconomy(EconomyHandlers.StockMinor); });
        }
        // Passenger feedback can activate the lazy city field during a callback.
        // Bind it now without scheduling anything until the first real deposit.
        if (world.City == null && world.Profile.City != null)
            result.Add(CityHandlers.Heat,()=> { if(dispatch) TickCity(CityHandlers.Heat); });
        // A city without its hourly development timer receives it at the start
        // of the next advanced minute (CITY-D024); bind it before that minute.
        if (world.City is {State.DevelopmentCallback: null})
            result.Add(CityHandlers.Development,()=> { if(dispatch) TickCity(CityHandlers.Development); });
        // A site's completion allocates a fresh identity and schedules its first
        // subsidiary callback. Bind potential IDs before advancing the clock.
        var sites=world.City?.State.Structures.Count(s=>!s.Construction.IsEmpty) ?? 0;
        // Dispatching clocks resolve this id range (Resolver) instead.
        for(var i=0;!dispatch && i<sites && i<=long.MaxValue-world.Spatial.NextEntityId;i++)
        {
            var handler=CityHandlers.Subsidiary(world.Spatial.NextEntityId+i);
            result.TryAdd(handler,()=> { if(dispatch) TickCity(handler); });
        }
        return result;
    }
    // P7-27: an hourly development step can start a construction site whose
    // voxel handlers did not exist when the minute's bindings were made.
    // Also the subsidiary of a site that completes in this minute, which takes a
    // fresh id. The hourly step may allocate any number of ids before it (city
    // roads, land lots, another site), so there is no upper bound.
    private Func<string, Action?>? Resolver(MixedWorld world)
    {
        // Economy follow-ups created during a minute (next game, record timeout,
        // audience phases) resolve to the economy dispatcher, which validates them.
        var economy=world.Economy != null;
        if (world.Profile.City == null) return economy ? handler => EconomyHandlers.IsEconomy(handler) ? () => TickEconomy(handler) : null : null;
        var next=world.Spatial.NextEntityId;
        return handler => economy && EconomyHandlers.IsEconomy(handler) ? () => TickEconomy(handler) : CityHandlers.IsConstruction(handler) ||
            CityHandlers.TryParseSubsidiary(handler,out var id) && id>=next ? () => TickCity(handler) : null;
    }
    public MixedSessionState(MixedConstructionState construction, TerrainProvenance provenance, bool constructionMode = false,
        ClockState? clock = null, bool paused = true, RandomStreamsState? random = null, long revision = 0,
        TrainCallback? trainCallback = null, StationCallback? stationCallback = null,
        CityScheduledCallback? cityCallback = null, Func<MixedWorld,CityStructure,long>? cityLandValue = null,
        EconomyScheduledCallback? economyCallback = null, DefinitionReference? defaultBell = null,
        WeatherState? weather = null)
    {
        if (defaultBell != null)
        {
            (construction.World.Profile.Stations ?? throw new ArgumentException("Unavailable departure bell.")).Bell(defaultBell);
            DefaultBell = defaultBell.ContributionId == StationBell.StandardId ? null : defaultBell;
        }
        if (revision < construction.World.Revision) throw new ArgumentException("Invalid mixed session revision.");
        provenance.Validate(construction.World.Terrain);
        Construction=construction; Provenance=provenance; ConstructionMode=constructionMode; Paused=paused; Revision=revision;
        Weather = weather ?? WeatherState.Clear;
        this.trainCallback=trainCallback ?? FleetMovement.Tick;
        this.stationCallback=stationCallback ?? StationStatistics.Tick;
        CityDispatcher=cityCallback; CityLandValue=cityLandValue ?? CityHeat.TotalLandValue; EconomyDispatcher=economyCallback;
        var bindings = Bindings(World);
        Clock = clock == null ? new(handlers:bindings,resolve:Resolver(World)) : Clock.Restore(clock,bindings,Resolver(World));
        Random = random == null ? new(RandomStreams.ReferenceSeed) : RandomStreams.Restore(random);
        ValidateBoundary();
    }
    private void ValidateBoundary()
    {
        var clock = Clock.Capture(); var pending = clock.Pending;
        Weather.Validate(clock.AbsoluteMinute);
        StationLifecycle.Validate(World.Stations,clock);
        // P8-05: economy state is live. Its callbacks join the shared detached
        // queue check (DetachedQueue), with or without a city.
        if(World.City != null || World.Economy != null)
        {
            if(World.City != null) _=new CityCandidate(Construction,clock,Random.Capture());
            else _=new EconomyCandidate(Construction,clock,Random.Capture());
            if((Fleet?.Trains ?? []).Any(t=>t.PurchaseMinute>clock.AbsoluteMinute))
                throw new ArgumentException("Purchase is newer than clock.");
            return;
        }
        var timers = StationLifecycle.Timers(World.Stations).ToDictionary(t => t.HandlerId,StringComparer.Ordinal);
        var construction=StationaryConstruction.Bindings(World);
        var deployed=(Fleet?.Trains ?? []).Where(t => t.State != TrainOperationalState.Unplaced).ToArray();
        var expected=construction.Keys.Concat(deployed.Select(t => TrainHandler(t.Id))).Concat(timers.Keys).ToHashSet(StringComparer.Ordinal);
        if (pending.Length != expected.Count || pending.Any(a => !expected.Contains(a.HandlerId) || (timers.ContainsKey(a.HandlerId) ? a != timers[a.HandlerId] : a.Interval != 0) ||
                construction.ContainsKey(a.HandlerId) && a.DueMinute - Clock.Time.AbsoluteMinute > 119) ||
            pending.Select(a => a.HandlerId).Distinct().Count() != expected.Count)
            throw new ArgumentException("Invalid mixed callback schedule/binding.");
        if (Construction.Accounts.Transactions.Any(t => t.AbsoluteMinute > Clock.Time.AbsoluteMinute) ||
            (Fleet?.Trains ?? []).Any(t => t.PurchaseMinute > Clock.Time.AbsoluteMinute))
            throw new ArgumentException("Booking/purchase is newer than clock.");
    }
    private void TickCity(string handler)
    {
        var candidate = CityConstruction.Dispatch(Construction, Clock, Random, handler, CityLandValue, CityDispatcher);
        ValidateCandidate(candidate);
        Construction=candidate; Revision=checked(Revision+1);
    }
    private void TickEconomy(string handler)
    {
        var candidate = EconomyScheduler.Dispatch(Construction, Clock, Random, handler, EconomyDispatcher, Weather.Kind);
        ValidateCandidate(candidate);
        Construction=candidate; Revision=checked(Revision+1);
    }
    private void TickConstruction(RailwayVoxel v)
    {
        var after=StationaryConstruction.Tick(this,v);
        if (!ReferenceEquals(after,Construction)) {Construction=after; Revision=checked(Revision+1);}
    }
    private void TickTrain(long trainId)
    {
        var before=Construction;
        var result=trainCallback(this,trainId);
        var candidate=result.Candidate ?? throw new ArgumentException("Missing train callback candidate.");
        ValidateCandidate(candidate,allowUnchanged:true);
        var after=candidate.World.Fleet?.Train(trainId) ?? throw new ArgumentException("Callback cannot sell its train.");
        if (after.State == TrainOperationalState.Unplaced ? result.NextDelay != null : result.NextDelay is null or <= 0)
            throw new ArgumentException("Invalid train callback continuation.");
        if (result.NextDelay is {} delay) Clock.Schedule(TrainHandler(trainId),delay);
        Construction=candidate;
        // Consume this callback's ordered intents on the detached minute, before
        // the next callback can query land value. The diagnostic array below is
        // never an input to consumption (including after Freeze/reconnect).
        Construction=StationPassengerFeedback.Apply(Construction,Clock,result.PassengerEffects);
        PassengerEffects=PassengerEffects.AddRange(result.PassengerEffects);
        DepartureBells=DepartureBells.AddRange(result.DepartureBells.Select(b =>
            b.FollowsDefault ? b with {Bell=DefaultBell ?? b.Bell,FollowsDefault=false} : b));
        if (!ReferenceEquals(before,Construction))
            Revision=checked(Revision+checked(World.Revision-before.World.Revision));
    }
    private void TickStation(string handlerId)
    {
        var timer=StationLifecycle.Timers(World.Stations).Single(t => t.HandlerId == handlerId);
        var candidate=stationCallback(this,handlerId);
        ValidateCandidate(candidate);
        var expected=timer with {Order=Clock.NextOrder,DueMinute=checked(Clock.Time.AbsoluteMinute+timer.Interval)};
        if (!StationLifecycle.Timers(candidate.World.Stations).Contains(expected)) throw new ArgumentException("Invalid station callback continuation.");
        Construction=candidate; Revision=checked(Revision+1);
    }
    // Terrain projection for mixed encoding/authoring; fleet and queue are carried
    // separately by MixedWire. These inert bindings never execute simulation.
    public TerrainSessionState CaptureTerrain()
    {
        return new(World.Terrain,Provenance,ConstructionMode,Clock.Capture(),Paused,Random.Capture(),Revision,Bindings(World,false));
    }
    public MixedSessionState Freeze() => new(Construction,Provenance,ConstructionMode,Clock.Capture(),Paused,Random.Capture(),Revision,trainCallback,stationCallback,CityDispatcher,CityLandValue,EconomyDispatcher,DefaultBell,Weather);
    public void SetPaused(bool paused)
    { if (Paused==paused) return; var next=checked(Revision+1); Paused=paused; Revision=next; }
    public void AdvanceOneMinute()
    {
        // Validate and rebind the entire detached successor BEFORE publication.
        // Any bad callback, booking, RNG use or queue overflow discards the batch.
        var next=Freeze(); next.ActivateDevelopment(); next.ActivateStocks();
        next.Weather = WeatherModel.Advance(next.Weather, next.Clock.Time.AddMinutes(1), next.Random.Seed);
        next.Clock.Advance(); next.Revision=checked(next.Revision+1);
        var passengerEffects=next.PassengerEffects; var departureBells=next.DepartureBells;
        var notices=EconomyScheduler.Notices(World.Economy,next.World.Economy);
        next=next.Freeze();
        var clock=Clock.Restore(next.Clock.Capture(),Bindings(next.World),Resolver(next.World));
        Construction=next.Construction; Random=next.Random; Revision=next.Revision; Clock=clock; Weather=next.Weather;
        PassengerEffects=passengerEffects; DepartureBells=departureBells; EconomyNotices=notices;
    }
    // CITY-D024: the source registers DevelopmentAlgorithm hourly at world
    // creation. Here a city without it (new, or saved before P7-26) gets one
    // on the frozen successor before its clock advances, first due at the next
    // whole hour, so a failed minute discards it too. Restoring never
    // schedules it, and CityConstruction's detached minute never activates it.
    private void ActivateDevelopment()
    {
        if(!CityDevelopmentSearch.NeedsTimer(World)) return;
        var (world,timer)=CityDevelopmentSearch.Activate(World,Clock.Time.AbsoluteMinute,Clock.NextOrder);
        if(Clock.ScheduleAt(CityHandlers.Development,timer.DueMinute,timer.Interval)!=timer.Registration)
            throw new InvalidOperationException("Development timer registration differs.");
        var candidate=new MixedConstructionState(world,Construction.Accounts);
        ValidateCandidate(candidate);
        Construction=candidate;
    }
    // ECON-D037 (plan adaptation, P8-14): ExAV creates the stock market with every
    // world (StockCompanyModule.onNewWorld). Here the economy lives on the mixed
    // world, so a mixed world whose profile carries the stock content and that has
    // no market yet (new, promoted from terrain, or saved before P8-14) opens it on
    // the frozen successor before its clock advances: creation draws on
    // `stock-economy`, then the major and minor registrations. A failed minute
    // discards it too; restoring never opens one. A world run from its 08:00
    // start is opened exactly as the source opens it.
    private static bool NeedsStocks(MixedWorld world) => world.Profile.StockMarket != null && world.Economy?.State.Stocks == null;
    private void ActivateStocks()
    {
        if(!NeedsStocks(World)) return;
        var economy=World.Economy?.State ?? EconomyState.Empty;
        var stocks=StockEconomy.Create(World.Profile.StockMarket!,Clock,StockDraws.From(Random));
        var candidate=Construction.ReplaceEconomy(World.Revision,new EconomyGraph(economy with {Stocks=stocks}),[],Clock.Time,EconomyOperations.StockOpen);
        ValidateCandidate(candidate);
        // The opening is its own world revision, as an economy tick is, so the
        // session revision keeps pace with it (development activation shares the
        // minute's own increment).
        Construction=candidate; Revision=checked(Revision+1);
    }
    private void ValidateCandidate(MixedConstructionState candidate, bool allowUnchanged = false)
    {
        if (ReferenceEquals(candidate.World,World))
        {
            if (!allowUnchanged || !ReferenceEquals(candidate.Accounts,Construction.Accounts))
                throw new ArgumentException("Invalid unchanged mixed successor.");
            return;
        }
        if (candidate.World.Profile != World.Profile || candidate.World.Revision != checked(World.Revision+1))
            throw new ArgumentException("Invalid mixed successor.");
        if (Fleet != null && candidate.World.Fleet == null) throw new ArgumentException("Cannot discard fleet graph.");
        if (World.Stations != null && candidate.World.Stations == null) throw new ArgumentException("Cannot discard station graph.");
        if(World.City != null && candidate.World.City == null) throw new ArgumentException("Cannot discard city graph.");
        if(World.Economy != null && candidate.World.Economy == null) throw new ArgumentException("Cannot discard economy graph.");
        if (!candidate.World.IsValidatedSuccessorOf(World))
            World.Replace(World.Revision,candidate.World.Terrain,candidate.World.Spatial.Capture(),candidate.World.Voxels,candidate.World.Slopes,
                candidate.World.SpeedLimits,candidate.World.Fleet,candidate.World.Stations,candidate.World.City,economy:candidate.World.Economy,signals:candidate.World.Signals);
        var before=Construction.Accounts; var after=candidate.Accounts;
        if (!ReferenceEquals(before, after) && (before.InitialCash != after.InitialCash || before.Settings != after.Settings || !ReferenceEquals(before.Baseline,after.Baseline) ||
            after.Transactions.Length < before.Transactions.Length ||
            !after.Transactions.AsSpan(0, before.Transactions.Length).SequenceEqual(before.Transactions.AsSpan()) ||
            after.Transactions.Skip(before.Transactions.Length).Any(t => t.WorldRevision != candidate.World.Revision || t.AbsoluteMinute != Clock.Time.AbsoluteMinute)))
            throw new ArgumentException("Invalid booking successor.");
    }
    // P8-08 (ECON-D006): the shared bankruptcy increment is an accounts rule, not a
    // world change. World, clock, queue and random streams carry over unchanged and
    // nothing is rescheduled; only later bookings rescue by the new value. The session
    // revision advances so the change is published like any other committed command.
    public MixedSessionState WithEconomicSettings(long expectedRevision, EconomicSettings settings)
    {
        if (Revision != expectedRevision) throw new InvalidOperationException("staleRevision");
        var accounts = Construction.Accounts.WithSettings(settings);
        if (ReferenceEquals(accounts, Construction.Accounts)) return this;
        return new(new(World,accounts),Provenance,ConstructionMode,Clock.Capture(),Paused,Random.Capture(),checked(Revision+1),
            trainCallback,stationCallback,CityDispatcher,CityLandValue,EconomyDispatcher,DefaultBell,Weather);
    }
    // Like the bankruptcy increment, the default bell is a shared rule outside the
    // world geometry: only the session revision advances, and later departures ring it.
    public MixedSessionState WithDefaultBell(DefinitionReference bell)
    {
        var next = bell.ContributionId == StationBell.StandardId ? null : bell;
        (World.Profile.Stations ?? throw new InvalidOperationException("operationUnavailable")).Bell(bell);
        if (next == DefaultBell) return this;
        return new(Construction,Provenance,ConstructionMode,Clock.Capture(),Paused,Random.Capture(),checked(Revision+1),
            trainCallback,stationCallback,CityDispatcher,CityLandValue,EconomyDispatcher,next,Weather);
    }
    // Like the default bell, only the session revision advances.
    public MixedSessionState WithInfo(WorldInfo info) =>
        new(new(World.WithInfo(info),Construction.Accounts),Provenance,ConstructionMode,Clock.Capture(),Paused,Random.Capture(),checked(Revision+1),
            trainCallback,stationCallback,CityDispatcher,CityLandValue,EconomyDispatcher,DefaultBell,Weather);
    public MixedSessionState Successor(long expectedRevision, MixedConstructionState candidate, bool constructionMode,
        RandomStreamsState? random = null, ClockState? clock = null)
    {
        if (Revision != expectedRevision) throw new InvalidOperationException("staleRevision");
        ValidateCandidate(candidate);
        var active=Bindings(candidate.World,false);
        var previous=Bindings(World,false);
        var schedule=clock ?? Clock.Capture();
        var beforeClock=Clock.Capture();
        if (schedule.AbsoluteMinute != beforeClock.AbsoluteMinute || schedule.NextOrder < beforeClock.NextOrder)
            throw new ArgumentException("Invalid successor clock boundary.");
        StationLifecycle.ValidateSuccessor(World.Stations,candidate.World.Stations,beforeClock);
        // Cancel ONLY callbacks owned by removed trains/sites/stations/platforms. Unknown
        // payloads must reject, rather than disappearing through a broad filter.
        schedule=schedule with {Pending=schedule.Pending.Where(a => !previous.ContainsKey(a.HandlerId) || active.ContainsKey(a.HandlerId)).ToImmutableArray()};
        return new(candidate,Provenance,constructionMode,schedule,Paused,random ?? Random.Capture(),checked(Revision+1),trainCallback,stationCallback,CityDispatcher,CityLandValue,EconomyDispatcher,DefaultBell,Weather);
    }
}
