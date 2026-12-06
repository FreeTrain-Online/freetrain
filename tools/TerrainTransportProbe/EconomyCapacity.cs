using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;

// P8-26: economy capacity and resource measurements on the EXAV-CITY-M city.
// The accepted P7-32 medium fixture (built only through production operations and
// the construction lifecycle, minute 8,580) is loaded with economy state through
// the production domain operations and run on the production minute:
//
//   baseline  Friday 23:00 to Monday 10:30 with the P8 stock market already open
//             (every mixed world opens it on its first minute, ECON-D037).
//   fill      stadiums beside the stations, counter loans and deposits, explicit-term
//             instruments that fall due inside the run, stock holdings.
//   run       to a horizon (default Y1-04-10 12:00, the P8-23 horizon): per-class
//             minute distributions, a daily census (bytes, journal, history,
//             listings, games), reopened-twin continuation, subsidiary trades.
//   commands  production SessionHost quotes, commands and reports on the loaded city.
//   scale     bank instruments up to the wire limit, and their timer bursts.
//
// Budgets (ECON-CAP-*) are in doc/web-parity-economy-capacity.md; nothing here
// changes production code, a limit or the content.
static class EconomyCapacity
{
    const long Day = GameTime.Day, Hour = GameTime.Hour;
    public const long MondayFill = 8 * Day + 10 * Hour + 30;   // Monday Y1-01-09 10:30, bank and stocks open
    public const long DefaultHorizon = 99 * Day + 12 * Hour;    // Monday Y1-04-10 12:00 (P8-23)
    const long SlowestClockMs = 400;                                   // ms per minute at the slowest nominal clock
    static readonly JsonSerializerOptions Out = new(WireJson.CreateOptions()) { WriteIndented = true };

    static string Hash(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));
    static MixedSessionState Open(byte[] bytes) => SaveCodec.ReadWorld(bytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static CityCandidate Candidate(MixedSessionState s) => new(s.Construction, s.Clock.Capture(), s.Random.Capture());
    static SessionHost Host(MixedSessionState s) => new(s, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
    static EconomyState Economy(MixedSessionState s) => s.World.Economy!.State;
    static string Text(long minute) { var t = new GameTime(minute); return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00} {t.HourOfDay:00}:{t.Minute:00}"; }

    sealed record Stat(int Count, double P50, double P95, double P99, double Max, double Mean, double Sum);
    static Stat Stats(IReadOnlyList<double> v)
    {
        if (v.Count == 0) return new(0, 0, 0, 0, 0, 0, 0);
        var a = v.Order().ToArray();
        double At(double q) => a[Math.Max(0, (int)Math.Ceiling(a.Length * q) - 1)];
        return new(a.Length, At(.5), At(.95), At(.99), a[^1], a.Average(), a.Sum());
    }

    // ---- Minute classes: one primary label per minute, from the callbacks it runs ----
    static string Class(long minute, IEnumerable<string> handlers)
    {
        var kinds = new HashSet<EconomyHandlerKind>();
        bool heat = false, development = false, construction = false;
        foreach (var h in handlers)
        {
            if (EconomyHandlers.IsEconomy(h)) kinds.Add(EconomyHandlers.Parse(h).Kind);
            else if (h == CityHandlers.Heat) heat = true;
            else if (h == CityHandlers.Development) development = true;
            else if (CityHandlers.IsConstruction(h)) construction = true;
        }
        if (kinds.Overlaps([EconomyHandlerKind.GamePlay, EconomyHandlerKind.GameReturnStart, EconomyHandlerKind.GameReturnEnd, EconomyHandlerKind.GameTimeout])) return "game";
        if (kinds.Overlaps([EconomyHandlerKind.LoanDue, EconomyHandlerKind.DepositDue])) return "bankDue";
        if (kinds.Contains(EconomyHandlerKind.LoanWarning)) return "bankWarning";
        if (kinds.Overlaps([EconomyHandlerKind.StadiumDecay, EconomyHandlerKind.StadiumNewYear])) return "stadiumYear";
        if (kinds.Overlaps([EconomyHandlerKind.StockMajor, EconomyHandlerKind.StockMinor])) return heat || development ? "stockWithCity" : "stock";
        if (minute % Day == 0) return "midnight";
        if (heat || development) return "cityHour";
        if (construction) return "construction";
        return "plain";
    }

    sealed class Recorder
    {
        public readonly Dictionary<string, List<double>> ByClass = [];
        public readonly List<(long Minute, double Ms, string Class)> Top = [];
        public int Overruns;
        public void Add(long minute, double ms, string cls)
        {
            if (!ByClass.TryGetValue(cls, out var l)) ByClass[cls] = l = [];
            l.Add(ms); if (ms > SlowestClockMs) Overruns++;
            if (Top.Count < 24 || ms > Top[^1].Ms)
            {
                Top.Add((minute, ms, cls)); Top.Sort((a, b) => b.Ms.CompareTo(a.Ms));
                if (Top.Count > 24) Top.RemoveAt(24);
            }
        }
        public object Report() => new
        {
            minutes = ByClass.Sum(c => c.Value.Count), overSlowestClock = Overruns,
            classes = ByClass.OrderBy(c => c.Key).ToDictionary(c => c.Key, c => Stats(c.Value)),
            all = Stats(ByClass.SelectMany(c => c.Value).ToList()),
            slowest = Top.Select(x => new { minute = x.Minute, at = Text(x.Minute), ms = x.Ms, cls = x.Class })
        };
    }

    sealed class Box(MixedSessionState s) { public MixedSessionState S = s; }

    // Steps the boxed state to `until`, recording each minute's class and cost.
    static void Advance(Box b, long until, Action<long, double, string> sink, Action<long>? every = null)
    {
        while (b.S.Clock.Time.AbsoluteMinute < until)
        {
            long minute = b.S.Clock.Time.AbsoluteMinute + 1;
            var handlers = b.S.Clock.Capture().Pending.Where(p => p.DueMinute == minute).Select(p => p.HandlerId).ToArray();
            var watch = Stopwatch.StartNew(); b.S.AdvanceOneMinute(); var ms = watch.Elapsed.TotalMilliseconds;
            sink(minute, ms, Class(minute, handlers));
            every?.Invoke(minute);
        }
    }
    static void Advance(MixedSessionState s, long until, Recorder rec) => Advance(new Box(s), until, rec.Add);

    // ---- Instruments through the production domain (counter rules and explicit terms) ----
    static MixedSessionState OpenInstrument(MixedSessionState s, bool loan, long amount, long term, bool counter)
    {
        if (counter)
        {
            var outcome = loan ? BankCounter.Borrow(s.Construction, s.Clock.Capture(), amount, (int)(term / GameTime.Year))
                               : BankCounter.Deposit(s.Construction, s.Clock.Capture(), amount, (int)(term / GameTime.Year));
            var after = s.Successor(s.Revision, outcome.Construction, s.ConstructionMode, clock: outcome.Clock);
            MixedWire.ValidateTransition(s, after); return after;
        }
        // Explicit terms (P8-25 bank timers): the counter's 1/3/5-year terms put every due date
        // beyond any practical run, so these open through the same timers with a shorter term.
        var live = Clock.Restore(s.Clock.Capture(), null, _ => static () => { });
        var economy = Economy(s);
        var (bank, calls) = loan ? BankTimers.OpenLoan(economy.Bank, amount, term, live) : BankTimers.OpenDeposit(economy.Bank, amount, term, live);
        var next = s.Construction.ReplaceEconomy(s.World.Revision, new EconomyGraph(economy with { Bank = bank }), calls, s.Clock.Time,
            loan ? EconomyOperations.BankBorrow : EconomyOperations.BankDeposit);
        var result = s.Successor(s.Revision, next, s.ConstructionMode, clock: EconomyTeardown.Cancel(live.Capture(), s.World, next.World));
        MixedWire.ValidateTransition(s, result); return result;
    }

    // Many instruments at one minute through the same timers, batched so a scale run does not pay
    // a whole-world validation per instrument (that per-command cost is measured separately).
    static MixedSessionState OpenBatch(MixedSessionState s, int loans, int deposits, long loanTerm, long depositTerm, long amount)
    {
        var live = Clock.Restore(s.Clock.Capture(), null, _ => static () => { });
        var economy = Economy(s); var bank = economy.Bank; var calls = new List<AccountCall>();
        for (int i = 0; i < loans; i++) { var (b, c) = BankTimers.OpenLoan(bank, amount, loanTerm, live); bank = b; calls.AddRange(c); }
        for (int i = 0; i < deposits; i++) { var (b, c) = BankTimers.OpenDeposit(bank, amount, depositTerm, live); bank = b; calls.AddRange(c); }
        var next = s.Construction.ReplaceEconomy(s.World.Revision, new EconomyGraph(economy with { Bank = bank }), calls, s.Clock.Time, EconomyOperations.BankBorrow);
        return s.Successor(s.Revision, next, s.ConstructionMode, clock: EconomyTeardown.Cancel(live.Capture(), s.World, next.World));
    }

    // ---- Stadium lots: flat vacant 10x6 blocks, best station reach first -----------------
    static List<(Location At, int Reach)> StadiumLots(MixedSessionState s, int count)
    {
        var space = s.World.Terrain.Space;
        var stations = s.World.Stations!.Buildings.Select(b => b.Location).ToArray();
        var def = RailwayProfiles.Bundled.City!.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
        bool Free(int x, int y)
        {
            if (x < 0 || y < 0 || x >= space.HorizontalSize || y >= space.VerticalSize) return true; // map edge counts as clear
            var p = space.ToLocation(new(x, y, 2));
            return s.World.Spatial.At(p).Status == VoxelStatus.Vacant && s.World.Terrain.At(p).Relation == GroundRelation.Ground;
        }
        var scored = new List<(Location At, int Reach)>();
        for (int y = 0; y + def.SizeY <= space.VerticalSize; y += 2)
            for (int x = 0; x + def.SizeX <= space.HorizontalSize; x += 2)
            {
                bool ok = true;
                for (int dx = -1; dx <= def.SizeX && ok; dx++) for (int dy = -1; dy <= def.SizeY && ok; dy++) ok = Free(x + dx, y + dy);
                if (!ok) continue;
                var at = space.ToLocation(new(x, y, 2));
                // The special listener reaches stations whose truncated distance to the anchor is under 20.
                int reach = stations.Count(c => (int)Math.Sqrt((double)(c.X - at.X) * (c.X - at.X) + (double)(c.Y - at.Y) * (c.Y - at.Y)) < 20);
                scored.Add((at, reach));
            }
        var found = new List<(Location At, int Reach)>();
        foreach (var c in scored.OrderByDescending(c => c.Reach).ThenBy(c => c.At.Y).ThenBy(c => c.At.X))
        {
            if (found.Count >= count) break;
            if (found.Any(f => Math.Abs(f.At.X - c.At.X) < def.SizeX + 2 && Math.Abs(f.At.Y - c.At.Y) < def.SizeY + 2)) continue;
            found.Add(c);
        }
        return found;
    }

    static object Census(MixedSessionState s, byte[]? bytes = null)
    {
        var e = Economy(s); var w = s.World; var acc = s.Construction.Accounts; var stocks = e.Stocks; var graph = w.Stations!;
        var pending = s.Clock.Capture().Pending;
        return new
        {
            minute = s.Clock.Time.AbsoluteMinute, at = Text(s.Clock.Time.AbsoluteMinute), saveBytes = bytes?.Length,
            cash = acc.Cash, transactions = acc.Transactions.Length, lastSequence = acc.LastSequence,
            pending = pending.Length, economyCallbacks = pending.Count(p => EconomyHandlers.IsEconomy(p.HandlerId)),
            listed = e.Subsidiaries.Listed.Length, ownedHalves = e.Subsidiaries.OwnedHalves.Length,
            loans = e.Bank.Loans.Length, deposits = e.Bank.Deposits.Length, totalDebt = e.Bank.TotalDebt, totalDeposit = e.Bank.TotalDeposit,
            companies = stocks?.Companies.Length, held = stocks?.Companies.Count(c => c.Owned > 0), news = stocks?.News.Length,
            stadiums = e.Stadiums.Length, games = e.Stadiums.Sum(x => x.Games.Length), past = e.Stadiums.Sum(x => x.Past.Length),
            matches = e.Stadiums.Sum(x => x.Matches), stadiumBase = e.Stadiums.Select(x => x.Base).ToArray(),
            producers = w.City!.State.Producers.Length, structures = w.City.State.Structures.Length,
            reach = e.Stadiums.Select(x => graph.ListenerMemberships.Count(m => m.Providers.Contains(x.OwnerId))).ToArray(),
            imports = graph.Buildings.Sum(b => (long)b.Imports.Today), exports = graph.Buildings.Sum(b => (long)b.Exports.Today),
            trainCalls = graph.Buildings.Sum(b => (long)b.Trains.Today)
        };
    }

    static void Write(string directory, string name, object value) =>
        File.WriteAllText(Path.Combine(directory, name), JsonSerializer.Serialize(value, Out) + "\n");

    // ---- Production quote/command/report path on a SessionHost -----------------------------
    static async Task<WireMessage> Send(SessionHost h, CommandPayload p) { var t = h.Enqueue(new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, p)); h.Pump(0); return await t; }
    static EconomyQuery Quote(SnapshotMessage s, string subject, string id) => new(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, subject, id);

    static object Timed(Func<object?> f, int repeats = 3)
    {
        var ms = new List<double>(); object? last = null;
        for (int i = 0; i < repeats; i++) { var w = Stopwatch.StartNew(); last = f(); ms.Add(w.Elapsed.TotalMilliseconds); }
        return new { first = ms[0], ms = Stats(ms), bytes = last == null ? 0 : JsonSerializer.SerializeToUtf8Bytes(last, Out).Length };
    }

    static async Task<object> Commands(MixedSessionState state)
    {
        var results = new Dictionary<string, object>();
        using var h = Host(state);
        var watch = Stopwatch.StartNew(); var snap = h.Snapshot(); var snapshotMs = watch.Elapsed.TotalMilliseconds;
        results["snapshot"] = new { ms = snapshotMs, packetBytes = StateTransfer.Serialize(snap).Length };
        var q = new AccountReportQuery(snap.WorldEpoch, snap.Revision, snap.Tick);
        results["accountReport"] = Timed(() => h.AccountReport(q));
        results["accountHistory"] = Timed(() => h.AccountHistoryReport(q));
        results["subsidiaryMarket"] = Timed(() => h.SubsidiaryMarketReport(q));
        results["balanceSheet"] = Timed(() => h.BalanceSheetReport(q));
        var e = Economy(state);
        var bank = Quote(snap, "bank", "1");
        results["bankQuote"] = Timed(() => h.PreviewEconomy(bank));
        var company = e.Stocks!.Companies[0];
        results["stockQuote"] = Timed(() => h.PreviewEconomy(Quote(snap, SessionHost.EconomyCompany, company.Id)));
        if (e.Stadiums.Length > 0) results["stadiumQuote"] = Timed(() => h.PreviewEconomy(Quote(snap, "stadium", e.Stadiums[0].OwnerId.ToString(CultureInfo.InvariantCulture))));
        if (e.Subsidiaries.Listed.Length > 0) results["subsidiaryQuote"] = Timed(() => h.PreviewEconomy(Quote(snap, "subsidiary", e.Subsidiaries.Listed[0].StructureId.ToString(CultureInfo.InvariantCulture))));

        async Task<object> Command(string name, Func<SnapshotMessage, CommandPayload> make, int repeats = 3)
        {
            var ms = new List<double>(); var codes = new List<string>();
            for (int i = 0; i < repeats; i++)
            {
                var sn = h.Snapshot(); var p = make(sn);
                var w = Stopwatch.StartNew(); var r = await Send(h, p); ms.Add(w.Elapsed.TotalMilliseconds);
                codes.Add(r is AcceptedMessage ? "accepted" : r is RejectedMessage j ? j.Code : r.GetType().Name);
            }
            var o = new { ms = Stats(ms), results = codes }; results[name] = o; return o;
        }
        var id = company.Id;
        await Command("stockBuy", sn => { var qq = Quote(sn, SessionHost.EconomyCompany, id); return new TradeStockCommand(qq, "buy", 1, h.PreviewEconomy(qq).Amount); });
        await Command("stockSell", sn => { var qq = Quote(sn, SessionHost.EconomyCompany, id); return new TradeStockCommand(qq, "sell", 1, h.PreviewEconomy(qq).Amount); });
        await Command("bankDeposit", sn => new DepositBankCommand(Quote(sn, "bank", "1"), 1, 1_000_000));
        await Command("bankBorrow", sn => new BorrowBankCommand(Quote(sn, "bank", "1"), 1, 1_000_000));
        await Command("bankRepay", sn =>
        {
            var qq = Quote(sn, "bank", "1"); var loan = h.PreviewEconomy(qq).Bank!.Loans[^1];
            return new RepayBankCommand(qq, [loan.Id], 1_000);
        });
        await Command("bankCancel", sn =>
        {
            var qq = Quote(sn, "bank", "1"); var d = h.PreviewEconomy(qq).Bank!.Deposits[^1];
            return new CancelDepositCommand(qq, [d.Id], "now", d.AmountToday);
        });
        if (e.Stadiums.Length > 0)
        {
            var owner = e.Stadiums[0].OwnerId.ToString(CultureInfo.InvariantCulture);
            await Command("stadiumReinforce", sn => { var qq = Quote(sn, "stadium", owner); return new InvestStadiumCommand(qq, "reinforce", h.PreviewEconomy(qq).Amount); });
            await Command("stadiumPublicize", sn => { var qq = Quote(sn, "stadium", owner); return new InvestStadiumCommand(qq, "publicize", h.PreviewEconomy(qq).Amount); });
        }
        if (e.Subsidiaries.Listed.Length > 0)
        {
            var listed = e.Subsidiaries.Listed;
            int next = 0;
            await Command("subsidiaryBuy", sn => { var qq = Quote(sn, "subsidiary", listed[next++ % listed.Length].StructureId.ToString(CultureInfo.InvariantCulture)); return new TradeSubsidiaryCommand(qq, "buy", h.PreviewEconomy(qq).Amount); });
        }
        var save = h.CaptureSave(); h.Pump(0); var bytes = await save;
        results["afterCommands"] = Census(Open(bytes), bytes);
        results["checkpoint"] = new { bytes = bytes.Length, sha256 = Hash(bytes) };
        return results;
    }

    // ---- Instrument scale: up to the wire limit, and the timer bursts ----------------------
    static async Task<object> Scale(string mode, string directory, byte[] preFill, bool loanDue)
    {
        var steps = new List<object>();
        var s = Open(preFill); var watch = Stopwatch.StartNew();
        var targets = mode == "small" ? new[] { 16, 256, 1024, 4096 } : new[] { 64, 256, 1024, 4096 };
        int each = 0; long amount = 1_000;
        foreach (var target in targets)
        {
            var open = new List<double>();
            // P8-28: advance by the number opened (it advanced by 64, so the small rows held
            // 16/208/976/4,048 of each kind, not 16/256/1,024/4,096).
            for (int n; each < target; each += n)
            {
                n = Math.Min(64, target - each);
                watch.Restart(); s = OpenBatch(s, n, n, BankTimers.WarningLead + 30, 90, amount); open.Add(watch.Elapsed.TotalMilliseconds / (2 * n));
            }
            watch.Restart(); MixedWire.ValidateAdmission(s); var admission = watch.Elapsed.TotalMilliseconds;
            watch.Restart(); var bytes = SaveCodec.Write(s); var writeMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart(); var reopened = Open(bytes); var reopenMs = watch.Elapsed.TotalMilliseconds;
            if (!SaveCodec.Write(reopened).AsSpan().SequenceEqual(bytes)) throw new Exception("Scale reopen differs.");
            watch.Restart(); var packet = StateTransfer.Serialize(MixedWire.Snapshot(s, 1)).Length; var packetMs = watch.Elapsed.TotalMilliseconds;
            using var h = Host(Open(bytes)); var snap = h.Snapshot();
            var quote = Timed(() => h.PreviewEconomy(Quote(snap, "bank", "1")), 5);
            var report = Timed(() => h.BalanceSheetReport(new(snap.WorldEpoch, snap.Revision, snap.Tick)), 3);
            var step = new Recorder(); var copy = Open(bytes); Advance(copy, copy.Clock.Time.AbsoluteMinute + 3, step);
            var repay = await RepayLatency(Open(bytes));
            var entry = new
            {
                instruments = each * 2, loans = each, deposits = each, openMsPerInstrument = Stats(open), admissionMs = admission,
                saveBytes = bytes.Length, writeMs, reopenMs, packetBytes = packet, packetMs, bankQuote = quote, balanceSheet = report,
                plainMinutes = step.Report(), repay, pending = s.Clock.Capture().Pending.Length, transactions = s.Construction.Accounts.Transactions.Length
            };
            steps.Add(entry);
            Console.WriteLine($"  scale {each * 2}: save {bytes.Length / 1024} KiB, reopen {reopenMs:F0} ms, packet {packet / 1024} KiB, quote first {((dynamic)quote).first:F1} ms");
        }
        // One more instrument than the wire limit admits is refused, not dropped.
        string overflow;
        try { var over = OpenInstrument(s, true, amount, BankTimers.WarningLead + 30, counter: false); MixedWire.ValidateAdmission(over); var b = SaveCodec.Write(over); Open(b); overflow = "admitted"; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException) { overflow = ex.GetType().Name + ": " + ex.Message; }

        // Bursts: all loan warnings land on one minute (+30), all deposits fall due on one minute (+90).
        var bursts = new List<object>(); var rec = new Recorder(); var burstState = s;
        var kinds = new Dictionary<long, List<string>>();
        var start = burstState.Clock.Time.AbsoluteMinute;
        Advance(burstState, start + 100, rec);
        bursts.Add(new { from = Text(start), through = Text(start + 100), warnings = "all loans at +30", dueDeposits = "all deposits at +90", minutes = rec.Report() });
        var afterBurst = SaveCodec.Write(burstState); Open(afterBurst);
        var burstCensus = Census(burstState, afterBurst);
        object? loanDueReport = null;
        if (loanDue)
        {
            // Loans only: a short deposit would renew every 90 minutes for the whole 31 days.
            var d = OpenBatch(Open(preFill), each, 0, BankTimers.WarningLead + 30, 90, amount);
            var due = new Recorder(); long dueStart = d.Clock.Time.AbsoluteMinute;
            Advance(d, dueStart + BankTimers.WarningLead + 60, due);
            var bytes = SaveCodec.Write(d); Open(bytes);
            loanDueReport = new { loans = each, from = Text(dueStart), through = Text(d.Clock.Time.AbsoluteMinute), minutes = due.Report(), census = Census(d, bytes) };
        }
        return new { mode, steps, overflow, bursts, burstCensus, loanDue = loanDueReport };
    }

    static async Task<object> RepayLatency(MixedSessionState s)
    {
        using var h = Host(s); var ms = new List<double>(); var codes = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            var sn = h.Snapshot(); var qq = Quote(sn, "bank", "1"); var loan = h.PreviewEconomy(qq).Bank!.Loans[0];
            var w = Stopwatch.StartNew(); var r = await Send(h, new RepayBankCommand(qq, [loan.Id], 1)); ms.Add(w.Elapsed.TotalMilliseconds);
            codes.Add(r is AcceptedMessage ? "accepted" : r is RejectedMessage j ? j.Code : r.GetType().Name);
        }
        return new { ms = Stats(ms), results = codes };
    }

    // Burst scaling: n loans (warning at +30) and n deposits (due at +90) opened in one minute from
    // pre-fill.json, then the minutes up to +100 run on the production minute, each timed.
    public static void Burst(string directory, int[] counts)
    {
        var preFill = File.ReadAllBytes(Path.Combine(directory, "pre-fill.json"));
        foreach (var n in counts)
        {
            var s = OpenBatch(Open(preFill), n, n, BankTimers.WarningLead + 30, 90, 1_000);
            var start = s.Clock.Time.AbsoluteMinute; var rec = new Recorder(); var total = Stopwatch.StartNew();
            var worst = new List<(long, double)>();
            while (s.Clock.Time.AbsoluteMinute < start + 100)
            {
                var w = Stopwatch.StartNew(); s.AdvanceOneMinute(); var ms = w.Elapsed.TotalMilliseconds;
                if (ms > 50) worst.Add((s.Clock.Time.AbsoluteMinute - start, ms));
            }
            Console.WriteLine($"burst {n}+{n}: {total.Elapsed.TotalSeconds:F1}s total; minutes over 50 ms: {string.Join(", ", worst.Select(x => $"+{x.Item1}={x.Item2:F0}ms"))}");
        }
    }

    // ======================================================================================
    public static async Task Run(string mode, string directory, long horizon = DefaultHorizon, string? fixture = null, bool scale = true, bool loanDue = false)
    {
        var total = Stopwatch.StartNew();
        Directory.CreateDirectory(directory);
        var cityDirectory = fixture ?? Path.Combine(directory, "city");
        var acceptedPath = Path.Combine(cityDirectory, "world.json");
        if (!File.Exists(acceptedPath)) CityCapacity.Run(mode, cityDirectory, acceptOnly: true);
        var acceptedBytes = File.ReadAllBytes(acceptedPath);
        var watch = Stopwatch.StartNew();
        var s = Open(acceptedBytes); var reopenMs = watch.Elapsed.TotalMilliseconds;
        Console.WriteLine($"economy {mode}: fixture {acceptedBytes.Length} bytes, reopen {reopenMs:F0} ms, {Text(s.Clock.Time.AbsoluteMinute)}, {total.Elapsed.TotalSeconds:F0}s");
        var fixtureCensus = Census(s, acceptedBytes);

        // ---- baseline: the city with the open stock market and nothing else ----------------
        var baseline = new Recorder();
        Advance(s, MondayFill, baseline);
        Console.WriteLine($"economy {mode}: baseline to {Text(s.Clock.Time.AbsoluteMinute)}, {total.Elapsed.TotalSeconds:F0}s");
        var preFill = SaveCodec.Write(s); File.WriteAllBytes(Path.Combine(directory, "pre-fill.json"), preFill);
        var preFillCensus = Census(s, preFill);

        // ---- fill ---------------------------------------------------------------------------
        var timings = new Dictionary<string, List<double>>();
        void Time(string key, double ms) { if (!timings.TryGetValue(key, out var l)) timings[key] = l = []; l.Add(ms); }
        var rejected = new List<object>();
        var stadiumDefinition = RailwayProfiles.Bundled.City!.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
        int stadiumBudget = mode == "small" ? 2 : 8;
        var lots = StadiumLots(s, stadiumBudget * 6);
        int placed = 0;
        foreach (var (at, _) in lots)
        {
            if (placed >= stadiumBudget) break;
            watch.Restart();
            try
            {
                var plan = FixedCityConstruction.Preview(Candidate(s), at, stadiumDefinition.Reference, CityConstructionCaller.LegacyPlayer);
                var next = FixedCityConstruction.Commit(s, plan);
                MixedWire.ValidateTransition(s, next); s = next; placed++;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { rejected.Add(new { family = "stadium", at, reason = ex.Message }); continue; }
            Time("stadiumPlace", watch.Elapsed.TotalMilliseconds);
        }
        int counterInstruments = mode == "small" ? 8 : 32;
        for (int i = 0; i < counterInstruments; i++)
        {
            watch.Restart(); s = OpenInstrument(s, true, 1_000_000, GameTime.Year, counter: true); Time("counterLoan", watch.Elapsed.TotalMilliseconds);
            watch.Restart(); s = OpenInstrument(s, false, 1_000_000, GameTime.Year, counter: true); Time("counterDeposit", watch.Elapsed.TotalMilliseconds);
        }
        // Explicit terms that fall due inside the run: loans warn 20-23 minutes in and fall due 31 days later
        // (a few distinct minutes), deposits fall due after nine days and renew.
        int burst = mode == "small" ? 64 : 256;
        for (int i = 0; i < burst; i++)
        {
            watch.Restart(); s = OpenInstrument(s, true, 100_000, BankTimers.WarningLead + 20 + i / 64, counter: false); Time("burstLoan", watch.Elapsed.TotalMilliseconds);
            watch.Restart(); s = OpenInstrument(s, false, 100_000, 9 * Day, counter: false); Time("burstDeposit", watch.Elapsed.TotalMilliseconds);
        }
        foreach (var c in Economy(s).Stocks!.Companies.Take(mode == "small" ? 16 : int.MaxValue))
        {
            watch.Restart();
            try { var next = StockTrading.Trade(s.Construction, c.Id, StockTrade.Buy, 1, s.Clock.Time); s = s.Successor(s.Revision, next, s.ConstructionMode); }
            catch (Exception ex) { rejected.Add(new { family = "stock", c.Id, reason = ex.Message }); continue; }
            Time("stockBuy", watch.Elapsed.TotalMilliseconds);
        }
        MixedWire.ValidateAdmission(s);
        var filled = SaveCodec.Write(s); File.WriteAllBytes(Path.Combine(directory, "filled.json"), filled);
        var filledCensus = Census(s, filled);
        var fillTimings = timings.ToDictionary(t => t.Key, t => Stats(t.Value));
        Console.WriteLine($"economy {mode}: filled {placed} stadiums; {JsonSerializer.Serialize(filledCensus)}; {total.Elapsed.TotalSeconds:F0}s");

        // ---- the loaded run ------------------------------------------------------------------
        var box = new Box(s); var loaded = new Recorder(); var dayRec = new Recorder();
        var days = new List<object>(); var twinChecks = new List<object>(); var subsidiaryTrades = new List<object>();
        MixedSessionState? twin = null; long twinFrom = 0; bool bought = false;
        const long TradeMinute = 36 * Day + 10 * Hour + 30;
        Advance(box, horizon, (m, ms, c) => { loaded.Add(m, ms, c); dayRec.Add(m, ms, c); }, minute =>
        {
            if (!bought && minute >= TradeMinute)
            {
                bought = true; var w = Stopwatch.StartNew(); int n = 0;
                foreach (var l in Economy(box.S).Subsidiaries.Listed.Take(mode == "small" ? 8 : 64).ToArray())
                {
                    var t = Stopwatch.StartNew();
                    try { var next = SubsidiaryTrading.Trade(box.S.Construction, l.StructureId, SubsidiaryTrade.Buy, box.S.Clock.Time); box.S = box.S.Successor(box.S.Revision, next, box.S.ConstructionMode); n++; Time("subsidiaryBuy", t.Elapsed.TotalMilliseconds); }
                    catch (Exception ex) { rejected.Add(new { family = "subsidiaryBuy", id = l.StructureId, reason = ex.Message }); }
                }
                subsidiaryTrades.Add(new { minute, at = Text(minute), bought = n, listed = Economy(box.S).Subsidiaries.Listed.Length, ms = w.Elapsed.TotalMilliseconds });
                twin = null; // the trade changed the live run; the next twin starts after it
            }
            twin?.AdvanceOneMinute();
            if (minute % Day == Day - 1)
            {
                var bytes = SaveCodec.Write(box.S); var c = Census(box.S, bytes);
                days.Add(new { day = minute / Day, census = c, minutes = dayRec.Report() }); dayRec = new();
                if (days.Count % 7 == 0) Console.WriteLine($"  {Text(minute)}: {bytes.Length / 1024} KiB, loaded p50 {Stats(loaded.ByClass.SelectMany(x => x.Value).ToList()).P50:F1} ms, {total.Elapsed.TotalSeconds:F0}s");
                if (twin != null)
                {
                    var same = bytes.AsSpan().SequenceEqual(SaveCodec.Write(twin));
                    twinChecks.Add(new { from = Text(twinFrom), to = Text(minute), exact = same });
                    if (!same) throw new Exception("Continuation differs at " + Text(minute));
                    twin = null;
                }
                if (minute / Day is 9 or 30 or 60 or 90 && twin == null) { twin = Open(bytes); twinFrom = minute; }
                Write(directory, "progress.json", new { mode, through = Text(minute), days });
            }
        });
        s = box.S;
        var final = SaveCodec.Write(s); File.WriteAllBytes(Path.Combine(directory, "world.json"), final);
        var finalCensus = Census(s, final);
        watch.Restart(); var reopened = Open(final); var finalReopenMs = watch.Elapsed.TotalMilliseconds;
        if (!SaveCodec.Write(reopened).AsSpan().SequenceEqual(final)) throw new Exception("Final reopen differs.");
        watch.Restart(); var finalPacket = StateTransfer.Serialize(MixedWire.Snapshot(s, 1)).Length; var finalPacketMs = watch.Elapsed.TotalMilliseconds;
        Console.WriteLine($"economy {mode}: ran to {Text(s.Clock.Time.AbsoluteMinute)}; {JsonSerializer.Serialize(finalCensus)}; {total.Elapsed.TotalSeconds:F0}s");

        var commands = await Commands(Open(final));
        object? scaleReport = null;
        if (scale) scaleReport = await Scale(mode, directory, preFill, loanDue || mode == "small");

        var space = s.World.Terrain.Space;
        Write(directory, "measurement.json", new
        {
            mode, stations = s.World.Stations!.Buildings.Length, trains = s.Fleet!.Trains.Length, providers = s.World.Stations.Listeners.Length, saveSha256 = Hash(final),
            scope = "P8-26 economy capacity on the EXAV-CITY fixture (medium) loaded with stadiums, bank instruments, stock holdings and subsidiaries; P11 owns performance acceptance",
            horizon = Text(horizon), slowestNominalClockMs = SlowestClockMs, seed = CityCapacity.Seed,
            dimensions = new { h = space.HorizontalSize, v = space.VerticalSize, z = space.Levels },
            contentSha256 = Hash(File.ReadAllBytes("src/FreeTrain.Online.Content/bundled-v2.json")),
            fixtureSha256 = Hash(acceptedBytes), preFillSha256 = Hash(preFill), filledSha256 = Hash(filled), finalSha256 = Hash(final),
            fixture = new { census = fixtureCensus, reopenMs }, preFill = preFillCensus, baseline = baseline.Report(),
            fill = new { stadiumLots = lots.Take(stadiumBudget * 2).Select(l => new { l.At, l.Reach }), placed, counterInstruments, burst, timings = fillTimings, rejected, census = filledCensus },
            loaded = loaded.Report(), days, twinChecks, subsidiaryTrades,
            final = new { census = finalCensus, saveBytes = final.Length, reopenMs = finalReopenMs, packetBytes = finalPacket, packetMs = finalPacketMs,
                managedRetainedBytes = GC.GetTotalMemory(true) },
            commands, scale = scaleReport, seconds = total.Elapsed.TotalSeconds
        });
        Console.WriteLine($"economy {mode}: done in {total.Elapsed.TotalSeconds:F0}s");
    }
}
