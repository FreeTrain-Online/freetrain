using System.Collections.Immutable;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Session;

// Constructed by a trusted adapter, never deserialized from a command's payload.
public enum ParticipantRole { Owner, Operator, Observer }
public sealed record ParticipantContext(string ParticipantId, ParticipantRole Role = ParticipantRole.Owner, string ConnectionId = "headless");
public sealed record PumpResult(int AdvancedTicks, int AppliedCommands);

public sealed partial class SessionHost : IDisposable
{
    private abstract record Work;
    private sealed record Boundary(Action Apply) : Work;
    private sealed record Queued(ParticipantContext Participant, CommandMessage Command, TaskCompletionSource<WireMessage> Completion) : Work
    {
        public bool InputInvalidated { get; set; }
    }
    private readonly object gate = new();
    private readonly Queue<Work> commands = new();
    private ReferenceWorld? referenceWorld;
    private TerrainSessionState? terrainState;
    private MixedSessionState? mixedState;
    private readonly Func<string, string, IEnumerable<TerrainPack>, RailwayProfile?>? railwayResolver;
    private readonly Func<string, string, IEnumerable<TerrainPack>, TerrainProfile?>? terrainResolver;
    public bool IsMixed => mixedState != null;
    public bool SavingAvailable => true;
    private readonly Dictionary<string, ParticipantContext> participants = new(StringComparer.Ordinal);
    // Only trusted adapters register contexts. Connection generations fence queued work
    // from a disconnected/replaced transport, even for the same participant ID.
    public void RegisterParticipant(ParticipantContext participant)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(participant.ParticipantId);
        if (!Enum.IsDefined(participant.Role)) throw new ArgumentOutOfRangeException(nameof(participant));
        lock (gate)
        {
            if (participants.TryGetValue(participant.ParticipantId, out var previous) && previous != participant)
            {
                if (creationJob?.Fence.ParticipantId == previous.ParticipantId) ClearCreation();
            }
            participants[participant.ParticipantId] = participant;
        }
    }
    public void DisconnectParticipant(ParticipantContext participant)
    {
        lock (gate)
        {
            if (!Current(participant)) return;
            participants.Remove(participant.ParticipantId);
            if (creationJob?.Fence.ConnectionId == participant.ConnectionId) ClearCreation();
        }
    }
    public void ResetParticipantInput(ParticipantContext participant)
    {
        lock (gate)
        {
            if (!Current(participant)) return;
            // A pre-reset input waiting in the FIFO must not restore held keys.
            // New inputs queued after this lifecycle event remain valid.
            foreach (var work in commands.OfType<Queued>())
                if (work.Participant == participant && work.Command.Payload is ControllerInputCommand) work.InputInvalidated = true;
        }
    }
    private bool Current(ParticipantContext participant) => participants.TryGetValue(participant.ParticipantId, out var current) && current == participant;
    private readonly int queueCapacity;
    private long sequence;
    private bool safetyPause;
    public const int MaximumTicksPerPump = 256;
    public const int MaximumCommandsPerBoundary = 64;
    public long WorldEpoch { get; private set; }
    public double PlaybackRate { get; private set; } = 1;
    private DateTimeOffset? lastRealtimePump;
    private double minuteAllowance;
    // P9-04: ExAV's clock menu (MainWindow.menuItem_ClockGo1..4) runs Slow/Normal/Fast/
    // Fastest as 200/100/50/1 ms timer intervals of two minutes each, i.e. 0.5×/1×/2× of
    // the port's 50 ms minute, and Fastest as a loop bound only by the CPU. A shared
    // server cannot be CPU-bound, so Fastest is the fixed 8× preset of P9-D004, paced by
    // FastestPumpBudget below. 0.125×/0.25× are the STRETCH-SMOOTH-TRAINS viewing presets.
    public const double FastestPlaybackRate = 8;
    public static readonly ImmutableArray<double> PlaybackRates = [0.125, 0.25, 0.5, 1, 2, FastestPlaybackRate];
    public static bool IsPlaybackRate(double rate) => rate is 0.125 or 0.25 or 0.5 or 1 or 2 or FastestPlaybackRate;
    // One pump catches up at most 100 ms of nominal time: four minutes up to Fast, 16 at Fastest.
    public static int CatchUpMinutes(double rate) => Math.Max(4, (int)(rate * 2));
    // Fastest steps one minute at a time and stops once the pump has spent this much wall
    // time, dropping the rest of its allowance, so a slow world runs below 8× instead of
    // delaying commands, leases and publication. Slower rates keep their earlier pacing.
    public static readonly TimeSpan FastestPumpBudget = TimeSpan.FromMilliseconds(30);
    private void ResetPlayback() { PlaybackRate = 1; minuteAllowance = 0; lastRealtimePump = null; }
    private bool IsPaused => CanonicalPaused;
    // Hard bankruptcy: funds ran out, so the clock stays paused and every command is
    // refused. Only replacing the world (load, import, new world) goes on from here.
    public bool IsGameOver { get { lock (gate) return mixedState?.Construction.Accounts.IsGameOver == true; } }
    private string? SetPlaybackRate(ParticipantContext participant, double rate)
    {
        if (participant.Role != ParticipantRole.Owner) return "notAuthorized";
        if (!IsPlaybackRate(rate)) return "invalidInput";
        if (mixedState != null) mixedState.ReviseSession();
        else if (terrainState != null) terrainState.ReviseSession();
        else referenceWorld!.ReviseSession();
        PlaybackRate = rate;
        minuteAllowance = 0;
        return null;
    }

    // Commands and leases are serviced on every 50ms network pump, even at 0.125×.
    // Preserve fractional minutes between pumps, but discard stall time and never
    // catch up more than 100 ms of nominal time in one pump (CatchUpMinutes).
    // `spent` reads the wall time used by this pump so far; tests substitute it.
    public PumpResult PumpRealtime(DateTimeOffset now, Func<TimeSpan>? spent = null)
    {
        lock (gate)
        {
            var watch = spent == null ? System.Diagnostics.Stopwatch.StartNew() : null;
            var paused = IsPaused;
            var rate = PlaybackRate;
            var epoch = WorldEpoch;
            var service = Pump(0, now);
            var elapsed = lastRealtimePump is {} previous ? (now - previous).TotalMilliseconds : 50;
            lastRealtimePump = now;
            if (IsPaused || paused || rate != PlaybackRate || epoch != WorldEpoch || service.AdvancedTicks > 0)
            {
                minuteAllowance = 0;
                return service;
            }
            if (elapsed > 100) elapsed = 50;
            minuteAllowance += Math.Max(0, elapsed) * PlaybackRate / 50;
            var minutes = Math.Min(CatchUpMinutes(rate), (int)minuteAllowance);
            minuteAllowance -= minutes;
            if (minutes == 0) return service;
            if (rate <= 2)
            {
                var simulation = Pump(minutes, now);
                return new(service.AdvancedTicks + simulation.AdvancedTicks,
                    service.AppliedCommands + simulation.AppliedCommands);
            }
            // Fastest: the first minute always runs; later ones only within the budget.
            int advanced = service.AdvancedTicks, applied = service.AppliedCommands;
            for (var i = 0; i < minutes; i++)
            {
                if (i > 0 && (spent?.Invoke() ?? watch!.Elapsed) >= FastestPumpBudget) { minuteAllowance = 0; break; }
                var step = Pump(1, now);
                advanced += step.AdvancedTicks; applied += step.AppliedCommands;
                if (step.AdvancedTicks == 0 || IsPaused || epoch != WorldEpoch) { minuteAllowance = 0; break; }
            }
            return new(advanced, applied);
        }
    }

    public SessionHost(ReferenceWorld referenceWorld, string ownerId, int queueCapacity = 256, long worldEpoch = 1,
        Func<string, string, IEnumerable<TerrainPack>, TerrainProfile?>? terrainResolver = null,
        Func<string, string, IEnumerable<TerrainPack>, RailwayProfile?>? railwayResolver = null)
    {
        ArgumentNullException.ThrowIfNull(referenceWorld);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);
        if (queueCapacity <= 0 || worldEpoch < 1) throw new ArgumentOutOfRangeException(nameof(queueCapacity));
        this.referenceWorld = referenceWorld;
        this.terrainResolver = terrainResolver; this.railwayResolver = railwayResolver;
        this.queueCapacity = queueCapacity;
        WorldEpoch = worldEpoch;
        participants.Add(ownerId, new(ownerId));
    }

    public SessionHost(TerrainSessionState terrainState, string ownerId,
        Func<string, string, IEnumerable<TerrainPack>, TerrainProfile?> terrainResolver, int queueCapacity = 256, long worldEpoch = 1,
        Func<string, string, IEnumerable<TerrainPack>, RailwayProfile?>? railwayResolver = null)
    {
        ArgumentNullException.ThrowIfNull(terrainState);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);
        if (queueCapacity <= 0 || worldEpoch < 1) throw new ArgumentOutOfRangeException(nameof(queueCapacity));
        this.terrainState = terrainState; this.terrainResolver = terrainResolver; this.railwayResolver = railwayResolver;
        this.queueCapacity = queueCapacity; WorldEpoch = worldEpoch; participants.Add(ownerId, new(ownerId));
    }

    public SessionHost(MixedSessionState state, string ownerId,
        Func<string, string, IEnumerable<TerrainPack>, TerrainProfile?> terrainResolver,
        Func<string, string, IEnumerable<TerrainPack>, RailwayProfile?> railwayResolver, int queueCapacity = 256, long worldEpoch = 1)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);
        if (queueCapacity <= 0 || worldEpoch < 1) throw new ArgumentOutOfRangeException(nameof(queueCapacity));
        if (!ReferenceEquals(railwayResolver(ProtocolIdentity.MixedRuleset,ProtocolIdentity.MixedContent,state.World.Profile.Terrain.Packs),state.World.Profile))
            throw new ArgumentException("Unavailable mixed profile.");
        MixedWire.ValidateAdmission(state);
        mixedState = state.Freeze(); this.terrainResolver = terrainResolver; this.railwayResolver = railwayResolver;
        this.queueCapacity = queueCapacity; WorldEpoch = worldEpoch; participants.Add(ownerId,new(ownerId));
    }
    // Trusted adapter hook. Live commands must derive geometry and booking from authoritative facts.
    public Task ApplyMixed(long expectedEpoch, long expectedRevision, MixedConstructionState candidate, bool constructionMode,
        ParticipantContext participant) => AtBoundary(() =>
    {
        if (!Current(participant) || participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
        if (WorldEpoch != expectedEpoch) throw new InvalidOperationException("staleEpoch");
        var state = mixedState ?? throw new InvalidOperationException("operationUnavailable");
        var proposed = state.Successor(expectedRevision,candidate,constructionMode);
        MixedWire.ValidateTransition(state,proposed);
        mixedState = proposed;
        return true;
    });

    // Trusted adapter hook for subsequent terrain tools; no public command/endpoint grants edit legality.
    public Task ApplyTerrain(long expectedEpoch, long expectedRevision, TerrainWorld candidate, bool constructionMode,
        ParticipantContext participant) => AtBoundary(() =>
    {
        if (!Current(participant) || participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
        if (WorldEpoch != expectedEpoch) throw new InvalidOperationException("staleEpoch");
        var state = terrainState ?? throw new InvalidOperationException("operationUnavailable");
        if (state.Revision != expectedRevision) throw new InvalidOperationException("staleRevision");
        // Reject candidates outside persistence/transport limits before publication.
        var proposed = new TerrainSessionState(candidate, state.Provenance, constructionMode,
            state.Clock.Capture(), state.Paused, state.Random.Capture(), checked(state.Revision + 1));
        SaveCodec.Write(proposed);
        state.Replace(expectedRevision, candidate, constructionMode);
        return true;
    });

    // Persistence joins exactly the same bounded FIFO as network commands.
    private Task<T> AtBoundary<T>(Func<T> action)
    {
        lock (gate)
        {
            if (commands.Count >= queueCapacity) return Task.FromException<T>(new InvalidOperationException("queueFull"));
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            commands.Enqueue(new Boundary(() => { try { completion.SetResult(action()); } catch (Exception ex) { completion.SetException(ex); } }));
            return completion.Task;
        }
    }
    public async Task<byte[]> CaptureSave(long? expectedEpoch = null, ParticipantContext? participant = null) =>
        (await Capture(expectedEpoch, participant, false))!;
    // The automatic checkpoint, or null when the game is over: the last one from before
    // the bankruptcy is what players can still load.
    public Task<byte[]?> CaptureCheckpoint() => Capture(null, null, true);
    private async Task<byte[]?> Capture(long? expectedEpoch, ParticipantContext? participant, bool unlessGameOver)
    {
        var capture = await AtBoundary<Func<byte[]>?>(() =>
        {
            if (unlessGameOver && IsGameOver) return null;
            if (participant != null && participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
            if (expectedEpoch != null && expectedEpoch != WorldEpoch) throw new InvalidOperationException("staleEpoch");
            return Freeze();
        });
        return capture == null ? null : await Task.Run(capture);
    }
    private Func<byte[]> Freeze()
    {
        if (mixedState is {} mixed)
        {
            var frozenMixed = mixed.Freeze();
            return () => SaveCodec.Write(frozenMixed);
        }
        if (terrainState is { } state)
        {
            // Freeze the small mutable clock/random/session header at the FIFO
            // boundary; immutable geometry is shared with the detached encoder.
            var frozen = new TerrainSessionState(state.World, state.Provenance, state.ConstructionMode,
                state.Clock.Capture(), state.Paused, state.Random.Capture(), state.Revision);
            return () => SaveCodec.Write(frozen);
        }
        var bytes = referenceWorld != null ? SaveCodec.Write(referenceWorld) : throw new InvalidDataException("savingUnavailable");
        return () => bytes;
    }
    public SaveCodec.LoadedWorld PrepareSave(ReadOnlyMemory<byte> save) => SaveCodec.ReadWorld(save.Span, terrainResolver, railwayResolver, mixedState?.TrainDispatcher, mixedState?.StationDispatcher,mixedState?.CityDispatcher,mixedState?.CityLandValue,mixedState?.EconomyDispatcher);
    public Task<SnapshotMessage> LoadSave(ReadOnlyMemory<byte> save, long? expectedEpoch = null, ParticipantContext? participant = null) => AtBoundary<SnapshotMessage>(() =>
    {
        if (participant != null && participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
        if (expectedEpoch != null && expectedEpoch != WorldEpoch) throw new InvalidOperationException("staleEpoch");
        var replacement = PrepareSave(save); // Validate completely before touching current state.
        return ReplacePreparedSave(replacement);
    });
    public Task<SnapshotMessage> ApplyPreparedSave(SaveCodec.LoadedWorld replacement, long expectedEpoch, ParticipantContext? participant) => AtBoundary(() =>
    {
        if (participant != null && participant.Role != ParticipantRole.Owner) throw new UnauthorizedAccessException();
        if (expectedEpoch != WorldEpoch) throw new InvalidOperationException("staleEpoch");
        return ReplacePreparedSave(replacement);
    });
    private SnapshotMessage ReplacePreparedSave(SaveCodec.LoadedWorld replacement)
    {
        if (!SavingAvailable) throw new InvalidDataException("incompatibleSave");
        if ((replacement.Reference != null ? 1 : 0) + (replacement.Terrain != null ? 1 : 0) + (replacement.Mixed != null ? 1 : 0) != 1)
            throw new InvalidDataException("invalidSave");
        // Only SaveCodec creates these validated handles. Recheck the receiving
        // host's exact installed profile without re-decoding large grids on FIFO.
        if (replacement.Mixed is {} mixed && !ReferenceEquals(railwayResolver?.Invoke(ProtocolIdentity.MixedRuleset,
            ProtocolIdentity.MixedContent,mixed.World.Profile.Terrain.Packs),mixed.World.Profile) ||
            replacement.Terrain is {} terrain && !ReferenceEquals(terrainResolver?.Invoke(TerrainProfile.Ruleset,
            TerrainProfile.ContentVersion,terrain.World.Profile.Packs),terrain.World.Profile))
            throw new InvalidDataException("incompatibleSave");
        var epoch = checked(WorldEpoch + 1);
        ClearCreation();
        referenceWorld = replacement.Reference;
        terrainState = replacement.Terrain; mixedState = replacement.Mixed;
        WorldEpoch = epoch;
        ResetPlayback(); HaltReason = null;
        safetyPause = false;
        return Snapshot();
    }

    // Bounded, coalesced lifecycle intent; only Pump mutates the world.
    public void RequestInputReset(bool pause)
    {
        lock (gate)
        {
            safetyPause |= pause;
            foreach(var queued in commands.OfType<Queued>())
                if(queued.Command.Payload is ControllerInputCommand)queued.InputInvalidated=true;
        }
    }

    // Completion means committed/rejected by Pump, never merely queued.
    public Task<WireMessage> Enqueue(ParticipantContext participant, CommandMessage command)
    {
        lock (gate)
        {
            if (!Current(participant) || participant.Role == ParticipantRole.Observer) return Task.FromResult<WireMessage>(Reject(command, "notAuthorized"));
            if (string.IsNullOrWhiteSpace(command.RequestId)) return Task.FromResult<WireMessage>(Reject(command, "invalidInput"));
            if (commands.Count >= queueCapacity) return Task.FromResult<WireMessage>(Reject(command, "queueFull"));
            var completion = new TaskCompletionSource<WireMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            commands.Enqueue(new Queued(participant, command, completion));
            return completion.Task;
        }
    }

    // The adapter supplies elapsed tick allowance. Even Pump(0) drains a bounded
    // FIFO prefix while paused. Locking serializes all callers; no timer callback reentry.
    public PumpResult Pump(int tickBudget = 0, DateTimeOffset? now = null)
    {
        if (tickBudget < 0 || tickBudget > MaximumTicksPerPump) throw new ArgumentOutOfRangeException(nameof(tickBudget));
        lock (gate) return PumpReference(tickBudget);
    }

    private bool CanonicalCanAdvance => mixedState?.CanAdvance ?? terrainState?.CanAdvance ?? referenceWorld!.CanAdvance;
    private bool CanonicalPaused => mixedState?.Paused ?? terrainState?.Paused ?? referenceWorld!.Paused;
    private long CanonicalRevision => mixedState?.Revision ?? terrainState?.Revision ?? referenceWorld!.Revision;
    private long CanonicalMinute => mixedState?.Clock.Time.AbsoluteMinute ?? terrainState?.Clock.Time.AbsoluteMinute ?? referenceWorld!.Clock.Time.AbsoluteMinute;
    private void CanonicalPause(bool paused) { if (mixedState != null) mixedState.SetPaused(paused); else if (terrainState != null) terrainState.SetPaused(paused); else referenceWorld!.SetPaused(paused); }
    // Why the host stopped a running clock by itself. Every read carries it until
    // a successful Run or minute, or a world replacement, clears it. A failure on
    // an already paused world (an explicit Step) leaves the published state and
    // revision unchanged; its rejection names the cause instead.
    public string? HaltReason { get; private set; }
    private string? lastHalt;
    private void Halt(string reason)
    {
        lastHalt = reason;
        if (CanonicalPaused) return;
        HaltReason = reason; CanonicalPause(true);
    }
    private bool CanonicalAdvance()
    {
        EnsureBellEpoch();
        var nextBellSequence=checked(bellSequence+1);
        try
        {
            if (mixedState != null)
            {
                var before = mixedState.World;
                mixedState.AdvanceOneMinute();
                RecordTrainMotion(before, mixedState);
            }
            else if (terrainState != null) terrainState.AdvanceOneMinute();
            else referenceWorld!.AdvanceOneMinute();
            RecordDepartureBells(nextBellSequence);
            HaltReason = null;
            if (IsGameOver) CanonicalPause(true);
            return true;
        }
        catch (CityConsumerUnavailableException)
        {
            // Missing later city consumers discard the detached minute and
            // resolve Step normally; cancellation/save/load remain available.
            Halt(HaltReasons.CityConsumerUnavailable);
            return false;
        }
        catch (EconomyConsumerUnavailableException)
        {
            // P8-05: a due economy callback without a reviewed consumer (stock
            // updates before P8-14) or on an open owner question (ECON-Q002)
            // discarded the whole minute; commands, saves and loads stay available.
            Halt(HaltReasons.EconomyConsumerUnavailable);
            return false;
        }
        catch (InvalidOperationException e) when (e.Message is "unboundJunctionController" or "unboundHarborController")
        {
            // A later-phase handler is unavailable. The detached minute has
            // already rolled back; keep the host responsive for withdrawal/load.
            Halt(HaltReasons.ControllerUnavailable);
            return false;
        }
        catch (MoneyLimitException)
        {
            // A scheduled booking would take funds past Int64 (ECON-D033). The minute
            // has rolled back; commands still run, so players can spend before Run.
            Halt(HaltReasons.MoneyLimit);
            return false;
        }
        catch (Exception e) when (e is OverflowException or ArgumentException or CityDevelopmentInvalidStateException)
        {
            // Candidate validation/arithmetic, or an explicit development
            // invalid state (CITY-D009), rejected this minute. Resolve an
            // explicit Step as rejected and stop realtime retries until resumed.
            Halt(HaltReasons.MinuteRejected);
            return false;
        }
    }
    private PumpResult PumpReference(int tickBudget)
    {
        var advanced = 0;
        var applied = 0;
        do
        {
            var count = Math.Min(commands.Count, MaximumCommandsPerBoundary);
            for (var i = 0; i < count && advanced < MaximumTicksPerPump; i++)
            {
                var work = commands.Dequeue();
                if (work is Boundary boundary) boundary.Apply();
                else
                {
                    var queued = (Queued)work;
                    Dictionary<string, string>? arguments = null;
                    string? code = !Current(queued.Participant) || queued.Participant.Role == ParticipantRole.Observer
                        ? "notAuthorized" : queued.Command.ExpectedWorldEpoch != WorldEpoch ? "staleEpoch" : null;
                    if (code == null && queued.InputInvalidated) code="invalidInput";
                    if (code == null && IsGameOver) code = Rejections.GameOver;
                    if (code == null)
                    {
                        switch (queued.Command.Payload)
                        {
                            case DeployFleetCommand deploy when deploy.Query != null: code = CommitFleetDeployment(deploy); break;
                            case TradeFleetCommand trade when trade.Query != null: code = CommitFleetTrade(trade); break;
                            case ManageFleetControllerCommand manage: code=ManageFleetController(manage); break;
                            case EditFleetRuleCommand rule: code=EditFleetRule(rule); break;
                            case AssignFleetControllerCommand assign: code=AssignFleetController(assign); break;
                            case ManageFleetGroupCommand group: code=ManageFleetGroup(group); break;
                            case ConfigureFleetColorCommand color: code=ConfigureFleetColor(color); break;
                            case ConfigureCitySettingsCommand settings when settings.Expected != null && settings.Settings != null:
                                code = ConfigureCitySettings(queued.Participant, settings, out arguments); break;
                            case RenameFleetCommand rename when rename.Name != null: code = RenameFleet(rename); break;
                            case SetAuthoringModeCommand mode: code = SetAuthoringMode(queued.Participant,mode); break;
                            case EditCornerCommand edit when edit.Query != null: code = AuthoringTerrain.IsAction(edit.Query.Action)?CommitAuthoring(edit.Query):CommitCorner(edit.Query); break;
                            case EditRailwayCommand edit when edit.Query != null: code = CommitRailway(edit.Query); break;
                            case LinkSignalCommand link when link.Signal != null && link.Expected != null && link.Points != null: code = LinkSignal(link); break;
                            case RenameStationCommand rename when rename.Name != null: code = RenameStationBuilding(rename); break;
                            case TradeLandCommand trade when trade.Query != null: code = CommitLand(trade); break;
                            case EditFixedCityCommand edit when edit.Query != null: code = CommitFixedCity(edit); break;
                            case CancelCityConstructionCommand cancel when cancel.Query != null: code = CancelCityConstruction(cancel); break;
                            case InvestStadiumCommand invest when invest.Query != null && invest.Action != null: code = InvestStadium(invest); break;
                            case TradeSubsidiaryCommand trade when trade.Query != null && trade.Action != null: code = TradeSubsidiary(trade); break;
                            case BorrowBankCommand borrow when borrow.Query != null: code = BorrowBank(borrow); break;
                            case DepositBankCommand deposit when deposit.Query != null: code = DepositBank(deposit); break;
                            case RepayBankCommand repay when repay.Query != null && repay.Loans != null: code = RepayBank(repay); break;
                            case CancelDepositCommand cancel when cancel.Query != null && cancel.Deposits != null && cancel.Mode != null: code = CancelDeposit(cancel); break;
                            case TradeStockCommand stock when stock.Query != null && stock.Action != null: code = TradeStock(stock); break;
                            case RenameStadiumCommand rename when rename.StadiumName != null && rename.TeamName != null: code = RenameStadium(rename); break;
                            case ConfigureBankruptcyCommand bankruptcy: code = ConfigureBankruptcy(queued.Participant, bankruptcy); break;
                            case ConfigureDefaultBellCommand bell: code = ConfigureDefaultBell(queued.Participant, bell); break;
                            case ConfigureWorldInfoCommand info: code = ConfigureWorldInfo(queued.Participant, info); break;
                            case EditStationBuildingCommand edit when edit.Query != null: code = CommitStationBuilding(edit); break;
                            case EditPassageCommand edit when edit.Query != null: code = CommitPassage(edit); break;
                            case EditThinPlatformCommand edit when edit.Query != null: code = CommitThinPlatform(edit); break;
                            case EditWidePlatformCommand edit when edit.Query != null: code = CommitWidePlatform(edit); break;
                            case EditPlatformPropertiesCommand edit when edit.Query != null: code = CommitPlatformProperties(edit); break;
                            case EditSlopeCommand edit when edit.Query != null: code = CommitSlope(edit.Query); break;
                            case RemoveObjectCommand remove when remove.Query != null: code = CommitRemoval(remove.Query); break;
                            case SetPlaybackRateCommand rate: code = SetPlaybackRate(queued.Participant, rate.Rate); break;
                            case RunCommand when CanonicalCanAdvance: CanonicalPause(false); HaltReason = null; break;
                            case RunCommand: code = "invalidInput"; break;
                            case PauseCommand: CanonicalPause(true); break;
                            case StepCommand when CanonicalPaused && CanonicalCanAdvance:
                                if (CanonicalAdvance()) advanced++;
                                else { code = "operationUnavailable"; if (lastHalt != null) arguments = new() { ["reason"] = lastHalt }; }
                                break;
                            case StepCommand: code = "invalidInput"; break;
                            default: code = "operationUnavailable"; break;
                        }
                    }
                    queued.Completion.SetResult(code == null
                        ? new AcceptedMessage(queued.Command.RequestId, WorldEpoch, ++sequence,
                            CanonicalMinute, CanonicalRevision)
                        : arguments == null ? Reject(queued.Command, code) : new RejectedMessage(queued.Command.RequestId, code, arguments));
                }
                applied++;
            }
            if (safetyPause || IsGameOver) { CanonicalPause(true); safetyPause = false; }
            if (!CanonicalCanAdvance) Halt(HaltReasons.ClockLimit);
            if (advanced >= tickBudget || CanonicalPaused) break;
            if (!CanonicalAdvance()) break;
            advanced++;
        } while (advanced < tickBudget);
        MaintainCreation();
        return new(advanced, applied);
    }

    private static RejectedMessage Reject(CommandMessage command, string code) => new(command.RequestId, code, new());
    public SpatialPreviewRead PreviewSpatial(SpatialQuery query)
    {
        lock (gate)
        {
            var snapshot = LiveSnapshot();
            return SpatialQueries.Preview(snapshot, query, terrainState == null && mixedState == null ? null :
                new(snapshot.Ruleset, snapshot.ContentVersion, "hv", snapshot.RequiredPacks.ToImmutableArray()));
        }
    }
    // Only the latest committed canonical state is retained.
    private SnapshotMessage? publishedSnapshot;
    private long publishedMotionSequence;
    private SnapshotMessage? publishedLiveSnapshot;
    private long publishedLiveMotionSequence;

    public SnapshotMessage LiveSnapshot()
    {
        lock (gate)
        {
            if (mixedState == null) return Snapshot();
            EnsureMotionEpoch();
            if (publishedLiveSnapshot is {} cached && cached.WorldEpoch == WorldEpoch &&
                cached.Revision == CanonicalRevision && cached.PlaybackRate == PlaybackRate && cached.HaltReason == HaltReason &&
                publishedLiveMotionSequence == motionSequence) return cached;
            publishedLiveMotionSequence = motionSequence;
            return publishedLiveSnapshot = MixedWire.LiveSnapshot(mixedState, WorldEpoch) with
                { PlaybackRate = PlaybackRate, TrainMotion = ReadTrainMotion(), HaltReason = HaltReason };
        }
    }

    public SnapshotMessage Snapshot()
    {
        lock (gate)
        {
            EnsureMotionEpoch();
            if (publishedSnapshot is {} cached && cached.WorldEpoch == WorldEpoch &&
                cached.Revision == CanonicalRevision && cached.PlaybackRate == PlaybackRate && cached.HaltReason == HaltReason &&
                publishedMotionSequence == motionSequence) return cached;
            publishedMotionSequence = motionSequence;
            return publishedSnapshot = BuildSnapshot();
        }
    }
    // Copy only for a halt: an unmodified terrain read keeps its publication
    // certificate, which the fast terrain difference requires.
    private SnapshotMessage BuildSnapshot() => HaltReason == null ? BuildRead() : BuildRead() with { HaltReason = HaltReason };
    private SnapshotMessage BuildRead()
    {
        if (mixedState != null) return MixedWire.Snapshot(mixedState,WorldEpoch) with { PlaybackRate = PlaybackRate, TrainMotion = ReadTrainMotion() };
        if (terrainState != null) return TerrainWire.Snapshot(terrainState, WorldEpoch, PlaybackRate);
        var reference = referenceWorld!;
        return new(WorldEpoch, reference.Revision, reference.Clock.Time.AbsoluteMinute, reference.Paused, 0,
            new(reference.Space.HorizontalSize,reference.Space.VerticalSize,reference.Space.Levels,"hv"),
            [], [], [], reference.Rails.Select(r => new TrackRead(new(r.Position.X,r.Position.Y,r.Position.Z),
                $"normal{r.Pattern}",0,r.EntityId)).ToArray(),
            ProtocolIdentity.ReferenceRuleset,ProtocolIdentity.ReferenceContent,ProtocolIdentity.ReferencePacks,
            reference.Spatial.Entities.Select(e => new SpatialEntityRead(e.Id,e.Revision,
                new(e.Definition.PackId,e.Definition.ContributionId,e.Definition.RecipeId),new(e.Anchor.X,e.Anchor.Y,e.Anchor.Z),
                e.Footprint.Members.Select(m => new VoxelMemberRead(new(m.Offset.X,m.Offset.Y,m.Offset.Z),m.Transparent)).ToArray(),
                e.Owned,e.SilentlyReclaimable,e.Value)).ToArray(), PlaybackRate: PlaybackRate);
    }
}
