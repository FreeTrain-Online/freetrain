using FreeTrain.Online.Contracts;
using FreeTrain.Online.Server;

internal static class SessionOutputTestExtensions
{
    internal static bool TryReadOutput(this NetworkSession session, NetworkSession.Peer peer, out WireMessage message)
    {
        if (session.TryBeginOutput(peer) is not { } work)
        {
            message = null!;
            return false;
        }
        message = Deliver(session, peer, work);
        return true;
    }

    internal static async ValueTask<WireMessage> ReadOutput(this NetworkSession session, NetworkSession.Peer peer)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var work = await session.NextOutput(peer, timeout.Token) ?? throw new InvalidOperationException("Peer stopped.");
        return Deliver(session, peer, work);
    }

    internal static WireMessage Deliver(this NetworkSession session, NetworkSession.Peer peer, NetworkSession.OutputWork work)
    {
        var message = session.PrepareOutput(work);
        var bytes = message is JoinMessage or SnapshotMessage ? 0 : OutboundWire.Serialize(message).Length;
        if (message is JoinMessage or SnapshotMessage) session.MarkTransfer(peer, work);
        session.RecordOutput(peer, work, message, bytes);
        session.CompleteOutput(peer, work);
        return message;
    }
}
