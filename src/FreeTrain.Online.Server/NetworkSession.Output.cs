using System.Diagnostics.Metrics;
using System.Threading.Channels;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Session;

namespace FreeTrain.Online.Server;

public sealed partial class NetworkSession
{
    internal static readonly TimeSpan OutputBudget = TimeSpan.FromSeconds(5);
    internal static readonly TimeSpan TransferBudget = TimeSpan.FromSeconds(30);
    internal const int MaximumOrderedBytes = 256 * 1024;
    private static readonly Meter outputMeter = new("FreeTrain.Online.SessionOutput");
    private static readonly Histogram<double> applyAge = outputMeter.CreateHistogram<double>("session.state.applied.age", "ms");

    public sealed class Peer
    {
        internal Peer(DateTimeOffset now, ParticipantContext participant, string? accessCredential, bool appliedRevisions,
            bool presence = false, bool checkpointStatus = false, bool worldLoading = false)
        {
            Participant = participant;
            AccessCredential = accessCredential;
            AppliedRevisions = appliedRevisions;
            Presence = presence;
            CheckpointStatus = CheckpointStatusPending = checkpointStatus;
            WorldLoading = WorldLoadingPending = worldLoading;
            LastSeen = Window = now;
        }

        public ParticipantContext Participant { get; }
        public CancellationTokenSource Stop { get; } = new();
        internal string? AccessCredential { get; }
        internal bool AppliedRevisions { get; }
        internal bool Presence { get; }
        // The roster changed since this peer was last told; one current list is sent when output is free.
        internal bool PresencePending;
        internal bool CheckpointStatus { get; }
        // The checkpoint outcome changed (or the peer just joined); the current one is sent when output is free.
        internal bool CheckpointStatusPending;
        internal bool WorldLoading { get; }
        // Exclusive loading started or ended (or the peer just joined).
        internal bool WorldLoadingPending;
        internal readonly Channel<byte> Signal = Channel.CreateBounded<byte>(new BoundedChannelOptions(1)
        { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });
        internal readonly Queue<OrderedOutput> Ordered = new();
        internal int OrderedBytes;
        internal StateTarget? Latest;
        internal (StateTarget Target, WireMessage Message)? Full;
        internal OutputWork? Sending;
        internal OutputWork? Awaiting;
        internal SnapshotMessage? LastSnapshot;
        internal EffectsBaselineMessage? EffectsBaseline;
        internal bool Joined;
        internal DateTimeOffset TransferConfirmedAt;
        internal DateTimeOffset LastSeen;
        internal DateTimeOffset Window;
        internal int Messages;
        internal void Wake() => Signal.Writer.TryWrite(0);
    }

    internal sealed record StateTarget(SnapshotMessage Snapshot, DateTimeOffset At, int Generation, EffectsBaselineMessage? EffectsBaseline = null);
    internal sealed record OrderedOutput(StateTarget? Target, WireMessage Message, int Bytes = 0, DateTimeOffset At = default);

    // Only the socket worker owns the payload. The gate protects its reservation,
    // predecessor and accounting while the worker differs, serializes and sends.
    internal sealed class OutputWork(SnapshotMessage? previous, StateTarget? target, WireMessage? message,
        EffectsBaselineMessage? baseline, DateTimeOffset at)
    {
        internal SnapshotMessage? Previous { get; } = previous;
        internal StateTarget? Target { get; } = target;
        internal WireMessage? Message { get; } = message;
        internal EffectsBaselineMessage? Baseline { get; } = baseline;
        internal DateTimeOffset At { get; } = at;
        internal bool IsTransfer { get; set; } = message is JoinMessage or SnapshotMessage;
        internal bool Applied { get; set; }
        internal int Bytes { get; set; }
    }

    private StateTarget Stage(SnapshotMessage snapshot, DateTimeOffset now, DepartureBellMessage? firstBell = null)
    {
        lastPublishedEpoch = snapshot.WorldEpoch;
        var baseline = host.EffectsBaseline();
        if (firstBell != null) baseline = baseline with { PublicationSequence = firstBell.PublicationSequence - 1 };
        var target = new StateTarget(snapshot, now, worldGeneration, baseline);
        foreach (var peer in peers.Values)
        {
            var previous = peer.Latest?.Snapshot ?? Current(peer.Full?.Target) ?? Current(peer.Sending?.Target) ?? peer.LastSnapshot;
            if (SameState(previous, snapshot)) continue;
            peer.Latest = target;
            peer.Wake();
        }
        return target;
    }

    private SnapshotMessage? Current(StateTarget? target) => target?.Generation == worldGeneration ? target.Snapshot : null;

    private static readonly ParticipantRole[] presenceOrder = [ParticipantRole.Owner, ParticipantRole.Operator, ParticipantRole.Observer];

    private void NotifyPresence()
    {
        foreach (var peer in peers.Values)
            if (peer.Presence) { peer.PresencePending = true; peer.Wake(); }
    }

    private void NotifyCheckpointStatus()
    {
        foreach (var peer in peers.Values)
            if (peer.CheckpointStatus) { peer.CheckpointStatusPending = true; peer.Wake(); }
    }

    private PresenceMessage Presence() => new(peers.Values
        .OrderBy(p => Array.IndexOf(presenceOrder, p.Participant.Role))
        .ThenBy(p => p.Participant.ParticipantId, StringComparer.Ordinal)
        .Select(p => new PresenceRead(p.Participant.ParticipantId, p.Participant.Role.ToString().ToLowerInvariant()))
        .ToArray());

    private static bool SameState(SnapshotMessage? previous, SnapshotMessage next) =>
        previous?.WorldEpoch == next.WorldEpoch && previous.Revision == next.Revision &&
        previous.Ruleset == next.Ruleset && previous.ContentVersion == next.ContentVersion;

    private void Enqueue(Peer peer, StateTarget? target, WireMessage message, DateTimeOffset at)
    {
        if (!IsActive(peer)) return;
        // Ordered messages have small bounded shapes. Coalesce duplicate
        // retries only while the same result is already queued for delivery.
        if ((message is AcceptedMessage or RejectedMessage) && peer.Ordered.Any(item => item.Message == message)) return;
        if (peer.Ordered.Count < options.OutputCapacity)
        {
            try
            {
                var bytes = OutboundWire.Serialize(message).Length;
                if (peer.OrderedBytes + bytes <= MaximumOrderedBytes)
                {
                    peer.Ordered.Enqueue(new(target, message, bytes, at));
                    peer.OrderedBytes += bytes;
                    peer.Wake();
                    return;
                }
            }
            catch (InvalidDataException) { }
        }
        StopOutput(peer, at, "orderedOutputLimit");
    }

    internal async ValueTask<OutputWork?> NextOutput(Peer peer, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            if (TryBeginOutput(peer) is { } work) return work;
            if (!await peer.Signal.Reader.WaitToReadAsync(cancellationToken)) break;
            peer.Signal.Reader.TryRead(out _);
        }
        return null;
    }

    internal OutputWork? TryBeginOutput(Peer peer)
    {
        lock (gate)
        {
            if (!IsActive(peer) || peer.Sending != null || peer.Awaiting != null) return null;
            if (peer.Full is { } full)
            {
                peer.Full = null;
                return peer.Sending = new(null, full.Target, full.Message, null, full.Target.At);
            }

            // After the join so the browser has a session; independent of any state target.
            if (peer.PresencePending && peer.Joined)
            {
                peer.PresencePending = false;
                return peer.Sending = new(null, null, Presence(), null, DateTimeOffset.UtcNow);
            }
            if (peer.CheckpointStatusPending && peer.Joined)
            {
                peer.CheckpointStatusPending = false;
                return peer.Sending = new(null, null, new CheckpointStatusMessage(checkpointError), null, DateTimeOffset.UtcNow);
            }
            // The end waits for the state play continues in, so the browser never uncovers an old one.
            if (peer.WorldLoadingPending && peer.Joined && (loading != null || peer.LastSnapshot != null))
            {
                peer.WorldLoadingPending = false;
                return peer.Sending = new(null, null, LoadingStatus(), null, DateTimeOffset.UtcNow);
            }

            if (peer.Ordered.TryPeek(out var entry))
            {
                if (entry.Target is { } required && !SameState(peer.LastSnapshot, required.Snapshot))
                    return BeginState(peer, required);
                peer.Ordered.Dequeue();
                peer.OrderedBytes -= entry.Bytes;
                return peer.Sending = new(null, null, entry.Message, null, entry.At) { Bytes = entry.Bytes };
            }

            if (peer.Latest is not { } latest) return null;
            peer.Latest = null;
            return SameState(peer.LastSnapshot, latest.Snapshot) ? null : BeginState(peer, latest);
        }
    }

    private static OutputWork BeginState(Peer peer, StateTarget target)
    {
        var previous = peer.LastSnapshot;
        var next = target.Snapshot;
        if (SameState(peer.Latest?.Snapshot, next)) peer.Latest = null;
        // A same-epoch full transfer keeps the effect cursor from this socket.
        // A new epoch starts just before any bells staged at this target.
        var baseline = peer.EffectsBaseline;
        var full = previous == null || previous.WorldEpoch != next.WorldEpoch ||
            previous.Ruleset != next.Ruleset || previous.ContentVersion != next.ContentVersion;
        if (full && baseline?.WorldEpoch != next.WorldEpoch)
            baseline = target.EffectsBaseline;
        return peer.Sending = new(previous, target, full ? next with { EffectsBaseline = baseline } : null, baseline, target.At);
    }

    // Keep shared diff/encoding work outside the session gate, including on
    // catch-up. The cache holds a single target and a bounded set of exact bases.
    private readonly object deltaGate = new();
    private SnapshotMessage? deltaTarget;
    private readonly Dictionary<SnapshotMessage, Lazy<WireMessage>> deltas = new(ReferenceEqualityComparer.Instance);

    internal WireMessage PrepareOutput(OutputWork work)
    {
        if (work.Message is { } message) return message;
        var target = work.Target!.Snapshot;
        var previous = work.Previous!;
        Lazy<WireMessage> shared;
        lock (deltaGate)
        {
            if (!ReferenceEquals(deltaTarget, target))
            {
                deltas.Clear();
                deltaTarget = target;
            }

            if (!deltas.TryGetValue(previous, out shared!))
            {
                shared = new(() => OutboundWire.FitDelta(Difference(previous, target), target, null));
                if (deltas.Count < options.MaximumPeers) deltas.Add(previous, shared);
            }
        }

        return shared.Value is SnapshotMessage fallback
            ? fallback with { EffectsBaseline = work.Baseline }
            : shared.Value;
    }

    internal bool MarkTransfer(Peer peer, OutputWork work)
    {
        lock (gate)
        {
            if (peer.Sending != work) return false;
            work.IsTransfer = true;
            return true;
        }
    }

    internal bool RecordOutput(Peer peer, OutputWork work, WireMessage message, int bytes)
    {
        lock (gate)
        {
            if (peer.Sending != work) return false;
            work.Bytes = bytes;
            if (work.Target is { } target)
            {
                if (target.Generation == worldGeneration && loading == null) peer.LastSnapshot = message switch
                {
                    SnapshotMessage snapshot => snapshot,
                    _ => target.Snapshot
                };
                // A resync requested during preparation supersedes this delta.
                if (peer.AppliedRevisions && peer.Full == null) peer.Awaiting = work;
                if (message is SnapshotMessage snapshotMessage && peer.Full == null)
                    peer.EffectsBaseline = snapshotMessage.EffectsBaseline;
            }
            return true;
        }
    }

    internal void CompleteOutput(Peer peer, OutputWork work, DateTimeOffset? timestamp = null)
    {
        lock (gate)
        {
            if (peer.Sending != work) return;
            peer.Sending = null;
            if (!peer.AppliedRevisions && work.IsTransfer)
            {
                peer.TransferConfirmedAt = timestamp ?? DateTimeOffset.UtcNow;
                if (work.Message is JoinMessage) peer.Joined = true;
            }
            if (work.Message is DepartureBellMessage bell && peer.EffectsBaseline is { } baseline &&
                baseline.LiveEpoch == bell.LiveEpoch && baseline.PublicationSequence < bell.PublicationSequence &&
                !peer.Ordered.Any(item => item.Message is DepartureBellMessage following &&
                    following.LiveEpoch == bell.LiveEpoch && following.PublicationSequence == bell.PublicationSequence))
                peer.EffectsBaseline = baseline with { PublicationSequence = bell.PublicationSequence };
            peer.Wake();
        }
    }

    internal bool Acknowledge(Peer peer, StateAppliedMessage message, DateTimeOffset now)
    {
        double age;
        lock (gate)
        {
            if (!IsActive(peer) || !peer.AppliedRevisions ||
                peer.Awaiting is not { Target: { } target } work ||
                target.Snapshot.WorldEpoch != message.WorldEpoch || target.Snapshot.Revision != message.Revision)
                return false;
            peer.Awaiting = null;
            work.Applied = true;
            if (work.IsTransfer) peer.TransferConfirmedAt = now;
            if (work.Message is JoinMessage) peer.Joined = true;
            age = (now - target.At).TotalMilliseconds;
            peer.Wake();
        }
        applyAge.Record(age);
        return true;
    }

    internal sealed record OutputBacklog(int OrderedCount, int QueuedBytes, int InFlightBytes, int AwaitingBytes,
        double OldestMilliseconds, bool HasLatest);

    internal OutputBacklog Backlog(Peer peer, DateTimeOffset now)
    {
        lock (gate)
        {
            var oldest = peer.Full?.Target.At ?? now;
            if (peer.Ordered.TryPeek(out var next) && next.At < oldest) oldest = next.At;
            if (peer.Latest is { } latest && latest.At < oldest) oldest = latest.At;
            if (peer.Sending is { } sending && sending.At < oldest) oldest = sending.At;
            if (peer.Awaiting is { } awaiting && awaiting.At < oldest) oldest = awaiting.At;
            return new(peer.Ordered.Count, peer.OrderedBytes, peer.Sending?.Bytes ?? 0,
                peer.Awaiting != peer.Sending ? peer.Awaiting?.Bytes ?? 0 : 0, (now - oldest).TotalMilliseconds, peer.Latest != null);
        }
    }

    private static bool Expired(Peer peer, DateTimeOffset now)
    {
        if (peer.Full is { Target: { } full } && now - full.At >= TransferBudget) return true;
        var state = peer.Sending ?? peer.Awaiting;
        if (state != null && (state.IsTransfer ? now - state.At >= TransferBudget : OrdinaryExpired(state.At)))
            return true;
        var head = peer.Ordered.TryPeek(out var first) ? first : null;
        if (head != null && now - head.At >= TransferBudget + OutputBudget) return true;
        if (peer.Full != null || state?.IsTransfer == true) return false;
        if (head != null && OrdinaryExpired(head.At)) return true;
        return peer.Latest is { } latest && OrdinaryExpired(latest.At);

        // Work staged during a bulk transfer gets time to drain after it.
        // Repeated transfers cannot extend the absolute retention limit.
        bool OrdinaryExpired(DateTimeOffset at) => now - at >= TransferBudget + OutputBudget ||
            now - at >= OutputBudget && now - peer.TransferConfirmedAt >= OutputBudget;
    }

    internal void OutputDeadline(Peer peer, OutputWork work)
    {
        lock (gate)
            if (IsActive(peer))
                StopOutput(peer, DateTimeOffset.UtcNow, work.IsTransfer ? "stateTransferDeadline" : "socketSendDeadline");
    }

    private void StopOutput(Peer peer, DateTimeOffset now, string reason)
    {
        var backlog = Backlog(peer, now);
        logger?.LogWarning("Session output stopped ({Reason}) for {ConnectionId}; ordered count {OrderedCount}, queued {QueuedBytes} bytes, " +
            "sending {InFlightBytes} bytes, awaiting apply {AwaitingBytes} bytes, oldest {OldestMilliseconds:F0} ms",
            reason, peer.Participant.ConnectionId, backlog.OrderedCount, backlog.QueuedBytes, backlog.InFlightBytes,
            backlog.AwaitingBytes, backlog.OldestMilliseconds);
        Disconnect(peer, now);
    }
}
