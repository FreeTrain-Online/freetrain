using FreeTrain.Online.Server;
using Xunit;

namespace FreeTrain.Online.Tests;

// P10-08: cancelling an import during its final load leaves the current world in place.
public sealed class ImportCancellationTests
{
    [Fact]
    public async Task Cancelling_during_the_final_load_keeps_the_world()
    {
        var session = new NetworkSession(new(), startupWorld: TestWorlds.SmallStartup());
        var epoch = session.WorldEpoch;
        using var cancellation = new CancellationTokenSource();
        var phases = new List<string>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.LoadSave(new byte[] { 0x7B, 0x7D }, epoch, null, cancellation.Token,
            phase => { phases.Add(phase); if (phase == "load") cancellation.Cancel(); }));
        Assert.Equal(["load"], phases);
        Assert.Equal(epoch, session.WorldEpoch);
        // The save worker is released: a later load is not refused as busy.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.LoadSave(new byte[] { 0x7B, 0x7D }, epoch, null, cancellation.Token));
    }
}
