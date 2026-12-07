using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public class PlaybackRateTests
{
    static readonly DateTimeOffset Start = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);
    static SessionHost Host() => new(SpatialReferenceScenario.Create(), "owner");
    static async Task<WireMessage> Send(SessionHost host, CommandPayload payload, ParticipantContext? participant = null)
    {
        var pending = host.Enqueue(participant ?? new("owner"), new(Guid.NewGuid().ToString(), host.WorldEpoch, payload));
        host.Pump();
        return await pending;
    }

    [Theory]
    [InlineData(0.125, 20)]
    [InlineData(0.25, 40)]
    [InlineData(0.5, 80)]
    [InlineData(1, 160)]
    [InlineData(2, 320)]
    [InlineData(8, 1280)]
    public async Task Realtime_pacing_scales_all_minutes_and_keeps_pause_and_step_exact(double rate, int minutes)
    {
        using var host = Host();
        var before = host.Snapshot();
        Assert.IsType<AcceptedMessage>(await Send(host, new SetPlaybackRateCommand(rate)));
        Assert.Equal(before.Tick, host.Snapshot().Tick);
        Assert.True(host.Snapshot().Paused);
        Assert.Equal(rate, StateDifference.Between(before, host.Snapshot()).PlaybackRate);
        await Send(host, new RunCommand());
        host.PumpRealtime(Start);
        var running = host.Snapshot().Tick;
        for (var i = 1; i <= 160; i++) host.PumpRealtime(Start.AddMilliseconds(i * 50));
        Assert.Equal(minutes, host.Snapshot().Tick - running);
        await Send(host, new PauseCommand());
        var paused = host.Snapshot().Tick;
        Assert.Equal(0, host.PumpRealtime(Start.AddHours(1)).AdvancedTicks);
        await Send(host, new StepCommand());
        Assert.Equal(paused + 1, host.Snapshot().Tick);
        Assert.True(host.Snapshot().Paused);
    }

    [Fact]
    public async Task Speed_changes_are_owner_only_validated_and_do_not_wait_for_a_slow_minute()
    {
        using var host = Host();
        var op = new ParticipantContext("operator", ParticipantRole.Operator);
        host.RegisterParticipant(op);
        Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await Send(host, new SetPlaybackRateCommand(2), op)).Code);
        foreach (var rate in new[] { 0, -1, 0.3, 3, 4, 16, double.NaN, double.PositiveInfinity })
            Assert.Equal("invalidInput", Assert.IsType<RejectedMessage>(await Send(host, new SetPlaybackRateCommand(rate))).Code);
        await Send(host, new SetPlaybackRateCommand(0.125));
        await Send(host, new RunCommand());
        host.PumpRealtime(Start);
        var tick = host.Snapshot().Tick;
        var pending = host.Enqueue(new("owner"), new("pause", host.WorldEpoch, new PauseCommand()));
        host.PumpRealtime(Start.AddMilliseconds(50));
        Assert.IsType<AcceptedMessage>(await pending);
        Assert.Equal(tick, host.Snapshot().Tick);
        Assert.True(host.Snapshot().Paused);
    }

    [Fact]
    public async Task Pause_rate_changes_and_stalls_discard_old_time_allowances()
    {
        using var host = Host();
        await Send(host, new SetPlaybackRateCommand(0.125));
        await Send(host, new RunCommand());
        host.PumpRealtime(Start);
        host.PumpRealtime(Start.AddMilliseconds(50));
        var before = host.Snapshot().Tick;
        var change = host.Enqueue(new("owner"), new("speed", host.WorldEpoch, new SetPlaybackRateCommand(2)));
        Assert.Equal(0, host.PumpRealtime(Start.AddMilliseconds(100)).AdvancedTicks);
        await change;
        Assert.Equal(2, host.PumpRealtime(Start.AddMilliseconds(150)).AdvancedTicks);
        Assert.Equal(2, host.PumpRealtime(Start.AddHours(1)).AdvancedTicks);
        Assert.Equal(before + 4, host.Snapshot().Tick);
    }

    [Fact]
    public async Task Equal_minutes_have_identical_saves_at_every_rate_and_loading_resets_speed()
    {
        byte[]? baseline = null;
        foreach (var rate in SessionHost.PlaybackRates)
        {
            using var host = Host();
            await Send(host, new SetPlaybackRateCommand(rate));
            host.PumpRealtime(Start);
            var start = host.Snapshot().Tick;
            await Send(host, new RunCommand());
            host.PumpRealtime(Start);
            for (var i = 1; i <= 16 / rate; i++) host.PumpRealtime(Start.AddMilliseconds(i * 50));
            Assert.Equal(16, host.Snapshot().Tick - start);
            await Send(host, new PauseCommand());
            var saveTask = host.CaptureSave(); host.Pump(); var save = await saveTask;
            if (baseline == null) baseline = save; else Assert.Equal(baseline, save);
            var load = host.LoadSave(save); host.Pump(); await load;
            Assert.Equal(1, host.Snapshot().PlaybackRate);
        }
    }

    // P9-04: ExAV Slow/Normal/Fast are 0.5×/1×/2× of the 50 ms minute; Fastest is the fixed
    // 8× preset (P9-D004). One pump never catches up more than 100 ms of nominal time.
    [Fact]
    public void Rates_follow_the_source_menu_and_catch_up_is_bounded_per_rate()
    {
        Assert.Equal([0.125, 0.25, 0.5, 1, 2, 8], SessionHost.PlaybackRates.ToArray());
        Assert.Equal(8, SessionHost.FastestPlaybackRate);
        Assert.All(SessionHost.PlaybackRates, rate => Assert.True(SessionHost.IsPlaybackRate(rate)));
        Assert.Equal([4, 4, 4, 4, 4, 16], SessionHost.PlaybackRates.Select(SessionHost.CatchUpMinutes).ToArray());
    }

    [Fact]
    public async Task Fastest_catches_up_one_hundred_milliseconds_and_discards_longer_stalls()
    {
        using var host = Host();
        await Send(host, new SetPlaybackRateCommand(8));
        await Send(host, new RunCommand());
        host.PumpRealtime(Start, () => TimeSpan.Zero);
        var tick = host.Snapshot().Tick;
        Assert.Equal(8, host.PumpRealtime(Start.AddMilliseconds(50), () => TimeSpan.Zero).AdvancedTicks);
        Assert.Equal(16, host.PumpRealtime(Start.AddMilliseconds(150), () => TimeSpan.Zero).AdvancedTicks);
        Assert.Equal(8, host.PumpRealtime(Start.AddSeconds(10), () => TimeSpan.Zero).AdvancedTicks);
        Assert.Equal(tick + 32, host.Snapshot().Tick);
    }

    // A slow world runs Fastest below 8× rather than holding the gate: after the first
    // minute, a pump stops once it has spent FastestPumpBudget and drops the remainder.
    [Fact]
    public async Task Fastest_stops_at_the_pump_budget_and_builds_no_debt()
    {
        using var host = Host();
        await Send(host, new SetPlaybackRateCommand(8));
        await Send(host, new RunCommand());
        host.PumpRealtime(Start, () => TimeSpan.Zero);
        var tick = host.Snapshot().Tick;
        // Every minute appears to cost 10 ms: minutes start at 0, 10 and 20 ms; the fourth would start at 30.
        for (var i = 1; i <= 4; i++)
        {
            var spent = 0;
            Assert.Equal(3, host.PumpRealtime(Start.AddMilliseconds(50 * i), () => TimeSpan.FromMilliseconds(10 * ++spent)).AdvancedTicks);
        }
        // Over budget before the second minute: one minute per pump, never a catch-up burst.
        Assert.Equal(1, host.PumpRealtime(Start.AddMilliseconds(250), () => SessionHost.FastestPumpBudget).AdvancedTicks);
        Assert.Equal(8, host.PumpRealtime(Start.AddMilliseconds(300), () => TimeSpan.Zero).AdvancedTicks);
        Assert.Equal(tick + 21, host.Snapshot().Tick);
        // Slower presets keep their earlier pacing whatever the budget reads.
        await Send(host, new SetPlaybackRateCommand(2));
        host.PumpRealtime(Start.AddMilliseconds(350), () => SessionHost.FastestPumpBudget);
        Assert.Equal(2, host.PumpRealtime(Start.AddMilliseconds(400), () => SessionHost.FastestPumpBudget).AdvancedTicks);
    }

    // ExAV freezes the clock while the window cannot focus, a construction controller is
    // active or a modal dialog is open (P9-F003). A shared clock never pauses for them.
    [Fact]
    public async Task Fastest_is_not_paused_by_a_peer_losing_focus_and_commands_still_apply_between_pumps()
    {
        using var host = Host();
        var op = new ParticipantContext("operator", ParticipantRole.Operator);
        host.RegisterParticipant(op);
        await Send(host, new SetPlaybackRateCommand(8));
        await Send(host, new RunCommand(), op);
        host.PumpRealtime(Start, () => TimeSpan.Zero);
        var tick = host.Snapshot().Tick;
        for (var i = 1; i <= 10; i++)
        {
            host.ResetParticipantInput(op);
            host.PumpRealtime(Start.AddMilliseconds(50 * i), () => TimeSpan.Zero);
        }
        Assert.Equal(tick + 80, host.Snapshot().Tick);
        Assert.Equal("notAuthorized", Assert.IsType<RejectedMessage>(await Send(host, new SetPlaybackRateCommand(1), op)).Code);
        var pause = host.Enqueue(op, new("pause", host.WorldEpoch, new PauseCommand()));
        Assert.Equal(0, host.PumpRealtime(Start.AddMilliseconds(550), () => TimeSpan.Zero).AdvancedTicks);
        Assert.IsType<AcceptedMessage>(await pause);
        Assert.Equal(8, host.Snapshot().PlaybackRate);
        await Send(host, new RunCommand(), op);
        host.PumpRealtime(Start.AddMilliseconds(600), () => TimeSpan.Zero);
        Assert.Equal(8, host.PumpRealtime(Start.AddMilliseconds(650), () => TimeSpan.Zero).AdvancedTicks);
    }

    // The gameplay-built two-train ring: equal minutes at Normal and at Fastest give
    // byte-identical saves (trains, accounts, random streams and callbacks), the motion
    // history keeps its sequence, and the rate is not saved (ExAV never saves the timer).
    [Fact]
    public async Task Fastest_on_a_moving_fleet_world_matches_normal_minute_for_minute()
    {
        var bytes = SaveCodec.Write(FleetMovementTests.BuildRing(quantity: 2));
        byte[]? baseline = null; long? motion = null;
        foreach (var rate in new[] { 1.0, 8 })
        {
            using var host = SessionComposition.CreateSavedHost(bytes);
            var owner = new ParticipantContext("operator-1");
            Assert.IsType<AcceptedMessage>(await Send(host, new SetPlaybackRateCommand(rate), owner));
            Assert.IsType<AcceptedMessage>(await Send(host, new RunCommand(), owner));
            var start = host.Snapshot().Tick;
            for (var i = 0; i < 240 / rate; i++) host.PumpRealtime(Start.AddMilliseconds(i * 50), () => TimeSpan.Zero);
            Assert.Equal((240L, false, (string?)null), (host.Snapshot().Tick - start, host.Snapshot().Paused, host.HaltReason));
            Assert.Equal(rate, host.Snapshot().PlaybackRate);
            var sequence = host.LiveSnapshot().TrainMotion!.Sequence;
            Assert.True(sequence > 0);
            if (motion == null) motion = sequence; else Assert.Equal(motion, sequence);
            await Send(host, new PauseCommand(), owner);
            var capture = host.CaptureSave(); host.Pump(); var save = await capture;
            if (baseline == null) baseline = save; else Assert.Equal(baseline, save);
            var load = host.LoadSave(save); host.Pump(); await load;
            Assert.Equal(1, host.Snapshot().PlaybackRate);
        }
    }
}
