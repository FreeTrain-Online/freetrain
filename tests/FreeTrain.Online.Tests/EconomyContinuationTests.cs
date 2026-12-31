using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;
using C = FreeTrain.Online.Tests.MixedCityContinuationTests;
using E = FreeTrain.Online.Tests.EconomyRegressionTests;
using I = FreeTrain.Online.Tests.IntegratedEconomyScenarioTests;

namespace FreeTrain.Online.Tests;

// P8-25: integrated save/reopen, checkpoint and recovery continuation for the economy.
//
// City pass: the P8-23 integrated city (seed 3, Y1-01-01 08:00 to Y1-04-10 12:00, with
// its owner commands) runs once more, minute by minute, beside a twin that is reopened
// from a disk checkpoint after every economy event minute and, at the first occurrence
// of every event class (the economy callback kinds, subsidiary listing, stock event
// date, stadium completion, month and the April fiscal year end) and of every owner
// command, a branch that is cut one minute before, at and one minute after it, written
// through one SaveStorage lifetime, read through another and run past the next hour. At
// the P8-23 milestones the twin equals the P8-23 production saves byte for byte and its
// observed quantities equal the independent prediction.
//
// Bank pass: the P8-23 city never reaches a bank timer (the counter offers terms of 1, 3
// or 5 years), so the loan warning, loan due and deposit due run on the P8-24 economy
// world with explicit terms, and doc/parity/economy-bank-timers.json
// (an independent model, no production code) predicts every event.
//
// Server and browser recovery run from scenes of the city pass: the minute before an
// event, the event minute and the uninterrupted hour after it.
public class EconomyContinuationTests(ITestOutputHelper output)
{
    const long Day = GameTime.Day, Hour = GameTime.Hour;
    static string J(object? value) => JsonSerializer.Serialize(value);

    // ---- Classes ---------------------------------------------------------------------

    // The classes of the minute that `before` executes to reach `after`.
    static IEnumerable<string> Classes(MixedSessionState before, MixedSessionState after)
    {
        var minute = after.Clock.Time.AbsoluteMinute;
        var e0 = before.World.Economy; var e1 = after.World.Economy;
        if (e0 != null)
            foreach (var kind in e0.Callbacks.Where(c => c.DueMinute == minute).Select(c => EconomyHandlers.Parse(c.HandlerId).Kind).Distinct())
                yield return kind.ToString();
        if (e1 != null)
        {
            var l0 = (e0?.State.Subsidiaries.Listed ?? []).Select(l => l.StructureId).ToHashSet();
            var l1 = e1.State.Subsidiaries.Listed.Select(l => l.StructureId).ToHashSet();
            if (l1.Except(l0).Any()) yield return "subsidiary-listing";
            if (l0.Except(l1).Any()) yield return "subsidiary-delisting";
            if (e0?.State.Stocks is { } s0 && e1.State.Stocks is { } s1 && !s0.NextEventDays.SequenceEqual(s1.NextEventDays))
                yield return "stock-event-date";
            if (e0?.State.Stadiums.IsEmpty != false && !e1.State.Stadiums.IsEmpty) yield return "stadium-completion";
        }
        var t0 = before.Clock.Time; var t1 = after.Clock.Time;
        if (t1.Month != t0.Month) yield return "month";
        if (t0.Month == 3 && t1.Month == 4) yield return "fiscal-year-end";
    }

    static void EconomyInvariants(MixedSessionState s)
    {
        var pending = s.Clock.Capture().Pending;
        Assert.Equal(pending.Length, pending.Select(p => p.HandlerId).Distinct().Count());
        Assert.Equal(pending.Length, pending.Select(p => p.Order).Distinct().Count());
        var queued = pending.Where(p => EconomyHandlers.IsEconomy(p.HandlerId)).OrderBy(p => p.HandlerId, StringComparer.Ordinal)
            .Select(p => (p.HandlerId, p.DueMinute, p.Order));
        var owned = (s.World.Economy?.Callbacks.AsEnumerable() ?? []).OrderBy(c => c.HandlerId, StringComparer.Ordinal)
            .Select(c => (c.HandlerId, c.DueMinute, c.Order));
        Assert.Equal(owned, queued);
        Assert.Equal(s.Construction.Accounts.Transactions[^1].CashAfter, s.Construction.Accounts.Cash);
    }

    static Dictionary<string, string> EconomyParts(MixedSessionState s)
    {
        var e = s.World.Economy;
        return new()
        {
            ["bank"] = J(e?.State.Bank), ["stocks"] = J(e?.State.Stocks), ["market"] = J(e?.State.Subsidiaries),
            ["stadiums"] = J(e?.State.Stadiums), ["economyCallbacks"] = J(e?.Callbacks),
            ["accounts"] = J(new { s.Construction.Accounts.Cash, s.Construction.Accounts.Transactions }),
            ["random"] = J(s.Random.Capture()), ["queue"] = J(s.Clock.Capture()),
        };
    }
    static void Same(MixedSessionState expected, MixedSessionState actual, string where, bool city)
    {
        var e = EconomyParts(expected); var a = EconomyParts(actual);
        foreach (var key in e.Keys) Assert.True(e[key] == a[key], $"{key} diverged {where}");
        if (city) C.Same(expected, actual, where);
        else Assert.True(SaveCodec.Write(expected).AsSpan().SequenceEqual(SaveCodec.Write(actual)), $"canonical bytes diverged {where}");
    }

    // A cut: written to disk and read back by another storage lifetime, then both copies
    // run through the next three minutes (compared each minute) and past the next hour.
    sealed class Cuts(string directory, bool city, Func<MixedSessionState, long, bool, Task<MixedSessionState>> run)
    {
        public long Branches, Minutes;
        public async Task Branch(MixedSessionState at, bool resumed, string label)
        {
            var live = at.Freeze(); var now = live.Clock.Time.AbsoluteMinute; var bytes = SaveCodec.Write(live);
            var read = await C.Checkpoint(directory, bytes);
            Assert.Equal(bytes, read);
            var reopened = I.Open(read); Assert.Equal(bytes, SaveCodec.Write(reopened));
            var until = (now + 3) / Hour * Hour + Hour + 1;
            // Each of the next three minutes is compared, then the run continues past the next hour.
            foreach (var target in new[] { now + 1, now + 2, now + 3, until })
            {
                live = await run(live, target, resumed || target > now + 1);
                reopened = await run(reopened, target, resumed || target > now + 1);
                Minutes += 2;
                Same(live, reopened, $"cut {now} ({label}) minute {target}", city);
            }
            EconomyInvariants(reopened); Branches++;
        }
    }

    // ---- The P8-23 city ------------------------------------------------------------------

    internal sealed record Scene(string Name, long Minute, byte[] Before, byte[] Site, byte[] Hour);
    sealed class CityResult
    {
        public readonly SortedDictionary<string, long> First = [];
        public readonly Dictionary<string, int> Counts = [];
        public readonly Dictionary<string, Scene> Scenes = [];
        public long Branches, BranchMinutes, Reopens;
        public readonly List<string> Milestones = [];
    }
    // Event class -> scene it opens: the first listing, the first game and the fiscal year end.
    static readonly Dictionary<string, string> SceneOf = new() { ["subsidiary-listing"] = "listing", ["GamePlay"] = "game", ["fiscal-year-end"] = "april" };

    static JsonObject Record() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Economy/economy-integrated-scenario.json")))!.AsObject();

    static readonly Lazy<Task<CityResult>> City = new(CityPass);
    static async Task<CityResult> CityPass()
    {
        var trace = await I.Traced.Value;
        var record = Record();
        var directory = Path.Combine(Path.GetTempPath(), "economy-continuation-" + Guid.NewGuid());
        var result = new CityResult();
        var cuts = new Cuts(directory, true, (s, until, resumed) => I.Run(s, until, null, new HashSet<long>(), resumed: resumed));
        var s = I.Open(await MixedCityScenarioTests.Constructed.Value); var twin = I.Open(await MixedCityScenarioTests.Constructed.Value);
        var milestones = I.MilestoneNames.ToDictionary(n => trace.Milestones[n].Minute);
        var scheduled = new SortedDictionary<long, List<string>>();
        var open = new Dictionary<string, (long Minute, byte[] Before, byte[] Site)>();
        try
        {
            while (true)
            {
                var t = s.Clock.Time.AbsoluteMinute;
                foreach (var (name, scene) in open.ToArray())
                    if (t == scene.Minute + Hour)
                    {
                        Assert.DoesNotContain(I.Actions, a => a.Minute > scene.Minute - 1 && a.Minute <= t);
                        result.Scenes[name] = new(name, scene.Minute, scene.Before, scene.Site, SaveCodec.Write(s)); open.Remove(name);
                    }
                var due = I.Actions.Where(a => a.Minute == t).ToArray();
                if (due.Length > 0)
                {
                    // Before the commands and after them, for the first command of every kind.
                    var kinds = due.Select(a => a.Kind).Distinct().Where(k => !result.First.ContainsKey("command-" + k)).ToArray();
                    foreach (var k in kinds) { result.First["command-" + k] = t; await cuts.Branch(s, false, "before command " + k); }
                    s = await I.Apply(s, due); twin = await I.Apply(twin, due);
                    Same(s, twin, $"twin after the commands at {t}", true);
                    foreach (var k in kinds) await cuts.Branch(s, true, "after command " + k);
                }
                if (milestones.TryGetValue(t, out var name2))
                {
                    var expected = trace.Saves[t];
                    Assert.True(expected.AsSpan().SequenceEqual(SaveCodec.Write(s)), $"{name2}: the run differs from the P8-23 save");
                    Assert.True(expected.AsSpan().SequenceEqual(SaveCodec.Write(twin)), $"{name2}: the reopened twin differs from the P8-23 save");
                    var observed = I.Observed(twin);
                    var predicted = record["milestones"]!.AsArray().Single(m => m!["name"]!.GetValue<string>() == name2)!["observed"]!.AsObject();
                    foreach (var (key, value) in predicted)
                        Assert.True(JsonNode.DeepEquals(value, observed[key]), $"{name2} {key}: the reopened twin differs from the prediction");
                    result.Milestones.Add(name2);
                }
                if (scheduled.Remove(t, out var classes)) await cuts.Branch(s, true, string.Join(",", classes));
                if (t >= I.Horizon) break;
                var before = s.Freeze();
                s.AdvanceOneMinute(); twin.AdvanceOneMinute();
                var minute = t + 1;
                var happened = Classes(before, s).Distinct().ToArray();
                foreach (var c in happened)
                {
                    result.Counts[c] = result.Counts.GetValueOrDefault(c) + 1;
                    if (!result.First.TryAdd(c, minute)) continue;
                    await cuts.Branch(before, true, "before " + c);
                    foreach (var at in new[] { minute, minute + 1 })
                        (scheduled.TryGetValue(at, out var l) ? l : scheduled[at] = []).Add(c);
                    if (SceneOf.TryGetValue(c, out var scene)) open[scene] = (minute, SaveCodec.Write(before), SaveCodec.Write(s));
                }
                if (happened.Length > 0)
                {
                    // Every economy event minute: the run equals the chain reopened from disk at every earlier one.
                    Same(s, twin, $"twin at {minute}", true);
                    twin = I.Open(await C.Checkpoint(directory, SaveCodec.Write(twin)));
                    result.Reopens++;
                }
            }
            EconomyInvariants(s); EconomyInvariants(twin);
            Same(s, twin, "horizon", true);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        result.Branches = cuts.Branches; result.BranchMinutes = cuts.Minutes;
        return result;
    }

    static readonly string[] CityRequired =
    [
        "StockMajor", "StockMinor", "GamePlay", "GameReturnStart", "GameReturnEnd", "subsidiary-listing", "stock-event-date",
        "stadium-completion", "month", "fiscal-year-end",
        "command-placeStadium", "command-deposit", "command-borrow", "command-stockBuy", "command-stockSell", "command-reinforce",
        "command-publicize", "command-subsidiaryBuy", "command-subsidiarySell", "command-repay", "command-cancelDeposit",
    ];

    [Fact]
    public async Task Every_economy_event_class_and_command_reopens_from_disk_and_replays_the_P8_23_oracle_exactly()
    {
        var r = await City.Value;
        foreach (var (c, m) in r.First.OrderBy(x => x.Value)) output.WriteLine($"{c} first {I.Text(m)} count {r.Counts.GetValueOrDefault(c)}");
        output.WriteLine($"{r.Branches} branches, {r.BranchMinutes} branch minutes, {r.Reopens} twin reopens");
        Assert.Empty(CityRequired.Except(r.First.Keys));
        // The oracle's event classes appear exactly as often as the oracle predicts.
        var record = Record();
        Assert.Equal(record["games"]!.AsArray().Count, r.Counts["GamePlay"]);
        // Several frequencies can move in one minute: count the distinct minutes.
        Assert.Equal(record["stockEvents"]!.AsArray().Select(e => e![0]!.GetValue<string>()).Distinct().Count(), r.Counts["stock-event-date"]);
        Assert.Equal(I.MilestoneNames, r.Milestones);
        // The fiscal year closes at April 1 00:00; the stadium opens before the first game.
        Assert.Equal(I.April, r.First["fiscal-year-end"]);
        Assert.True(r.First["stadium-completion"] < r.First["GamePlay"]);
        Assert.Equal(["listing", "game", "april"], new[] { "listing", "game", "april" }.Where(r.Scenes.ContainsKey));
    }

    [Fact]
    public async Task Event_scenes_are_uninterrupted_oracle_successors()
    {
        var r = await City.Value;
        Assert.Equal(I.April, r.Scenes["april"].Minute);
        foreach (var scene in r.Scenes.Values)
        {
            var s = I.Open(scene.Before); s.AdvanceOneMinute();
            Assert.Equal(scene.Site, SaveCodec.Write(s));
            for (var i = 0; i < 60; i++) s.AdvanceOneMinute();
            Assert.Equal(scene.Hour, SaveCodec.Write(s));
            Assert.Equal(scene.Minute + Hour, s.Clock.Time.AbsoluteMinute);
        }
        // The first game: one play booking pair, then the audience returns an hour later.
        var game = I.Open(r.Scenes["game"].Site).World.Economy!.State.Stadiums.Single();
        Assert.Equal(1, game.Matches);
        Assert.Equal(StadiumState.BaseAudience, I.Open(r.Scenes["game"].Before).World.Economy!.State.Stadiums.Single().Base);
        if (Environment.GetEnvironmentVariable("FREETRAIN_ECONOMY_CONTINUATION_OUTPUT") is { } path)
        {
            File.WriteAllBytes(path, r.Scenes["game"].Before);
            File.WriteAllBytes(path + ".site.json", r.Scenes["game"].Site);
            File.WriteAllBytes(path + ".expected.json", r.Scenes["game"].Hour);
            File.WriteAllBytes(path + ".april.json", r.Scenes["april"].Before);
            File.WriteAllBytes(path + ".april.site.json", r.Scenes["april"].Site);
            File.WriteAllBytes(path + ".april.expected.json", r.Scenes["april"].Hour);
        }
    }

    // ---- The bank timers on the P8-24 economy world --------------------------------------

    // A deposit of 366 days earns the one-year rate when it matures and renews.
    const long DepositDays = 366;
    sealed class BankResult
    {
        public JsonObject Inputs = new();
        public readonly JsonArray Events = [];
        public readonly SortedDictionary<string, long> First = [];
        public long Branches, BranchMinutes, Reopens;
    }
    static JsonObject BankRows(BankState bank) => new()
    {
        ["loans"] = new JsonArray([.. bank.Loans.Select(l => (JsonNode)new JsonArray(l.Id, l.Principal, I.Text(l.StartMinute), I.Text(l.DueMinute), l.FixedInterest))]),
        ["deposits"] = new JsonArray([.. bank.Deposits.Select(d => (JsonNode)new JsonArray(d.Id, d.Principal, I.Text(d.StartMinute), I.Text(d.DueMinute), d.RenewAtDue))]),
        ["totalDebt"] = bank.TotalDebt, ["totalDeposit"] = bank.TotalDeposit,
    };

    static readonly Lazy<Task<BankResult>> Bank = new(BankPass);
    static async Task<BankResult> BankPass()
    {
        var directory = Path.Combine(Path.GetTempPath(), "economy-bank-timers-" + Guid.NewGuid());
        var s = E.World(deposit: DepositDays); var twin = E.World(deposit: DepositDays);
        var built = s.Clock.Time.AbsoluteMinute;
        var bank0 = s.World.Economy!.State.Bank; var loan = bank0.Loans.Single(); var deposit = bank0.Deposits.Single();
        var until = deposit.DueMinute + 2 * Day;
        var result = new BankResult
        {
            Inputs = new()
            {
                ["built"] = I.Text(built), ["builtMinute"] = built, ["until"] = I.Text(until), ["untilMinute"] = until,
                ["loan"] = new JsonObject { ["id"] = loan.Id, ["principal"] = loan.Principal, ["termMinutes"] = loan.DueMinute - loan.StartMinute },
                ["deposit"] = new JsonObject { ["id"] = deposit.Id, ["principal"] = deposit.Principal, ["termMinutes"] = deposit.DueMinute - deposit.StartMinute },
            },
        };
        Assert.Equal((built, built), (loan.StartMinute, deposit.StartMinute));
        var cuts = new Cuts(directory, false, (state, to, _) => { while (state.Clock.Time.AbsoluteMinute < to) state.AdvanceOneMinute(); return Task.FromResult(state); });
        var scheduled = new SortedDictionary<long, List<string>>();
        try
        {
            while (s.Clock.Time.AbsoluteMinute < until)
            {
                var t = s.Clock.Time.AbsoluteMinute;
                if (scheduled.Remove(t, out var classes)) await cuts.Branch(s, true, string.Join(",", classes));
                // Only minutes that run an economy callback need the state before them.
                var economyMinute = s.World.Economy!.Callbacks.Any(c => c.DueMinute == t + 1);
                var before = economyMinute ? s.Freeze() : null;
                s.AdvanceOneMinute(); twin.AdvanceOneMinute();
                if (before == null) continue;
                var minute = t + 1;
                var happened = Classes(before, s).Distinct().ToArray();
                foreach (var c in happened)
                {
                    if (!result.First.TryAdd(c, minute)) continue;
                    await cuts.Branch(before, true, "before " + c);
                    foreach (var at in new[] { minute, minute + 1 })
                        (scheduled.TryGetValue(at, out var l) ? l : scheduled[at] = []).Add(c);
                }
                foreach (var kind in happened.Where(c => c is "LoanWarning" or "LoanDue" or "DepositDue"))
                    result.Events.Add(new JsonObject
                    {
                        ["at"] = I.Text(minute), ["kind"] = kind,
                        ["bookings"] = new JsonArray([.. s.Construction.Accounts.Transactions.Where(x => x.Sequence > before.Construction.Accounts.LastSequence && x.Operation.StartsWith("bank", StringComparison.Ordinal))
                            .Select(x => (JsonNode)new JsonArray(x.Operation, x.Revenue, x.Expenditure))]),
                        ["bank"] = BankRows(s.World.Economy!.State.Bank),
                    });
                Same(s, twin, $"twin at {minute}", false);
                twin = I.Open(await C.Checkpoint(directory, SaveCodec.Write(twin)));
                result.Reopens++;
            }
            EconomyInvariants(s); EconomyInvariants(twin);
            Same(s, twin, "bank horizon", false);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        result.Branches = cuts.Branches; result.BranchMinutes = cuts.Minutes;
        return result;
    }

    [Fact]
    public async Task Loan_warning_loan_due_and_deposit_due_reopen_exactly_and_equal_the_independent_prediction()
    {
        var r = await Bank.Value;
        foreach (var (c, m) in r.First.OrderBy(x => x.Value)) output.WriteLine($"{c} first {I.Text(m)}");
        output.WriteLine($"{r.Branches} branches, {r.BranchMinutes} branch minutes, {r.Reopens} twin reopens");
        Assert.Empty(new[] { "LoanWarning", "LoanDue", "DepositDue", "StockMajor", "StockMinor", "GamePlay", "GameReturnStart", "GameReturnEnd",
            "GameTimeout", "StadiumDecay", "StadiumNewYear" }.Except(r.First.Keys));
        if (Environment.GetEnvironmentVariable("FREETRAIN_BANK_TIMERS_INPUTS") is { } path)
        {
            File.WriteAllText(path, r.Inputs.ToJsonString());
            File.WriteAllText(path + ".production.json", r.Events.ToJsonString());
        }
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Economy/economy-bank-timers.json")))!.AsObject();
        Assert.True(JsonNode.DeepEquals(record["inputs"], r.Inputs), "The production world is not the record's input world");
        Assert.True(JsonNode.DeepEquals(record["events"], r.Events), $"record:     {record["events"]!.ToJsonString()}\nproduction: {r.Events.ToJsonString()}");
        Assert.Equal(["LoanWarning", "LoanDue", "DepositDue"], r.Events.Select(e => e!["kind"]!.GetValue<string>()));
    }

    // ---- Server backup, shutdown, kill, restart and restore -------------------------------

    static async Task Steps(NetworkTests.Harness server, long epoch, int count)
    {
        using var socket = await server.Connect();
        Assert.IsType<JoinMessage>(await NetworkTests.Read(socket));
        for (var i = 0; i < count; i++)
        {
            var id = "p8-25-" + Guid.NewGuid().ToString("N");
            await NetworkTests.Send(socket, new CommandMessage(id, epoch, new StepCommand()));
            Assert.IsType<AcceptedMessage>(await NetworkTests.Until(socket, m => m is AcceptedMessage a && a.RequestId == id || m is RejectedMessage));
        }
        socket.Abort();
    }
    static async Task<byte[]> Download(NetworkTests.Harness server) => await server.Http.GetByteArrayAsync("/api/saves/download");
    static async Task<System.Net.Http.HttpResponseMessage> Post(NetworkTests.Harness server, string path, long epoch, byte[]? body = null) =>
        await server.Http.PostAsync($"{path}?expectedWorldEpoch={epoch}", body == null ? null : new System.Net.Http.ByteArrayContent(body));

    [Theory]
    [InlineData("listing")]
    [InlineData("game")]
    [InlineData("april")]
    public async Task Backup_shutdown_torn_write_restart_and_independent_restore_continue_the_economy_exactly(string name)
    {
        var scene = (await City.Value).Scenes[name];
        var directory = Path.Combine(Path.GetTempPath(), "economy-server-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        string File(string file) => Path.Combine(directory, file);
        try
        {
            System.IO.File.WriteAllBytes(File("checkpoint.json"), scene.Before);
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                Assert.Equal(scene.Before, await Download(server));
                // The Owner's backup in a named slot.
                Assert.True((await Post(server, "/api/saves/slot1/save", epoch)).IsSuccessStatusCode);
                Assert.Equal(scene.Before, System.IO.File.ReadAllBytes(File("slot1.json")));
                // The event minute, stepped over the socket.
                await Steps(server, epoch, 1);
                Assert.Equal(scene.Site, await Download(server));
            }
            // Graceful shutdown writes the final checkpoint.
            Assert.Equal(scene.Site, System.IO.File.ReadAllBytes(File("checkpoint.json")));
            // A crash during a later checkpoint write leaves only its temporary file.
            System.IO.File.WriteAllBytes(File(".save-" + Guid.NewGuid().ToString("N") + ".tmp"), scene.Site.AsSpan(0, scene.Site.Length / 2).ToArray());
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                Assert.Contains("\"startupError\":null", await server.Http.GetStringAsync("/api/saves/status"));
                Assert.Equal(scene.Site, await Download(server));
                await Steps(server, epoch, 60);
                Assert.Equal(scene.Hour, await Download(server));
                // Independent restore: the backup reopens and replays the event minute.
                Assert.True((await Post(server, "/api/saves/slot1/load", epoch)).IsSuccessStatusCode);
                Assert.Equal(scene.Before, await Download(server));
                await Steps(server, epoch + 1, 1);
                Assert.Equal(scene.Site, await Download(server));
                Assert.True((await Post(server, "/api/saves/checkpoint/save", epoch + 1)).IsSuccessStatusCode);
            }
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                Assert.Equal(scene.Site, await Download(server));
                await Steps(server, epoch, 60);
                Assert.Equal(scene.Hour, await Download(server));
            }
            Assert.Equal(scene.Before, System.IO.File.ReadAllBytes(File("slot1.json")));
        }
        finally { Directory.Delete(directory, true); }
    }

    // ---- Corrupt, oversized and forged inputs ------------------------------------------------

    static byte[] Edit(byte[] bytes, Action<JsonNode> edit)
    { var node = JsonNode.Parse(bytes)!; edit(node); return Encoding.UTF8.GetBytes(node.ToJsonString()); }
    internal static byte[] Invalid(string kind, byte[] good) => kind switch
    {
        "corrupt" => good.AsSpan(0, good.Length / 2).ToArray(),
        "pack" => Edit(good, n => n["requiredPacks"]![0]!["version"] = "999"),
        "format" => Edit(good, n => n["mixed"]!["economy"]!["format"] = 2),
        "deposit-timer" => Edit(good, n => n["mixed"]!["economy"]!["bank"]!["deposits"]![0]!["dueCallback"]!["handlerId"] = "economy/bank/deposit/99/due"),
        "stadium-host" => Edit(good, n => n["mixed"]!["economy"]!["stadiums"]![0]!["ownerId"] = "999999"),
        "stock-days" => Edit(good, n => n["mixed"]!["economy"]!["stocks"]!["nextEventDays"] = new JsonArray(1, 2, 3)),
        "queue" => Edit(good, n =>
        {
            var pending = n["mixed"]!["queue"]!["pending"]!.AsArray();
            pending.RemoveAt(pending.ToList().FindIndex(p => p!["handlerId"]!.GetValue<string>().StartsWith("economy/", StringComparison.Ordinal)));
        }),
        _ => throw new ArgumentException(kind),
    };
    const long Oversized = SaveCodec.MaximumBytes + 1;

    [Theory]
    [InlineData("corrupt", "invalidSave")]
    [InlineData("pack", "incompatibleSave")]
    [InlineData("format", "invalidSave")]
    [InlineData("deposit-timer", "invalidSave")]
    [InlineData("stadium-host", "invalidSave")]
    [InlineData("stock-days", "invalidSave")]
    [InlineData("queue", "invalidSave")]
    [InlineData("oversized", "saveTooLarge")]
    public async Task Rejected_economy_checkpoints_uploads_and_slots_preserve_the_world_and_named_files(string kind, string code)
    {
        var scene = (await City.Value).Scenes["game"];
        var directory = Path.Combine(Path.GetTempPath(), "economy-recovery-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        string File(string file) => Path.Combine(directory, file);
        void Bad(string file)
        {
            if (kind != "oversized") { System.IO.File.WriteAllBytes(File(file), Invalid(kind, scene.Site)); return; }
            using var f = new FileStream(File(file), FileMode.Create); f.SetLength(Oversized);
        }
        byte[] Fingerprint(string file) => kind == "oversized" ? BitConverter.GetBytes(new FileInfo(File(file)).Length) : System.IO.File.ReadAllBytes(File(file));
        try
        {
            Bad("checkpoint.json"); Bad("slot3.json");
            System.IO.File.WriteAllBytes(File("slot1.json"), scene.Before);
            var slot3 = Fingerprint("slot3.json");
            var checkpoint = Fingerprint("checkpoint.json");
            if (kind == "pack") TestWorlds.StartupKeepsThenRemoveCheckpoint(directory, " 999 (loaded: ");
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                var epoch = (await server.Bootstrap()).WorldEpoch;
                // The rejected checkpoint is reported and discarded; named slots stay. With no operator connected, the
                // new world may already have been checkpointed in its place, so it must be gone or different.
                Assert.True(!System.IO.File.Exists(File("checkpoint.json")) || !Fingerprint("checkpoint.json").AsSpan().SequenceEqual(checkpoint));
                Assert.Contains(kind == "pack" ? "\"startupError\":null" : $"\"startupError\":\"{code}\"", await server.Http.GetStringAsync("/api/saves/status"));
                Assert.Equal(scene.Before, System.IO.File.ReadAllBytes(File("slot1.json")));
                // Restore the backup, then continue it over the game minute.
                Assert.True((await Post(server, "/api/saves/slot1/load", epoch)).IsSuccessStatusCode);
                epoch++;
                await Steps(server, epoch, 1);
                Assert.Equal(scene.Site, await Download(server));
                // A rejected upload and a rejected slot change neither the world nor the file.
                if (kind != "oversized")
                {
                    var upload = await Post(server, "/api/saves/upload", epoch, Invalid(kind, scene.Site));
                    Assert.False(upload.IsSuccessStatusCode);
                    Assert.Contains(code, await upload.Content.ReadAsStringAsync());
                    Assert.Equal(scene.Site, await Download(server));
                }
                var load = await Post(server, "/api/saves/slot3/load", epoch);
                Assert.False(load.IsSuccessStatusCode);
                Assert.Contains(code, await load.Content.ReadAsStringAsync());
                Assert.Equal(scene.Site, await Download(server));
                Assert.Equal(slot3, Fingerprint("slot3.json"));
                Assert.True((await Post(server, "/api/saves/checkpoint/save", epoch)).IsSuccessStatusCode);
            }
            await using (var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true))
            {
                await server.Bootstrap();
                Assert.Equal(scene.Site, await Download(server));
                Assert.Equal(slot3, Fingerprint("slot3.json"));
                Assert.Equal(scene.Before, System.IO.File.ReadAllBytes(File("slot1.json")));
            }
        }
        finally { Directory.Delete(directory, true); }
    }
}
