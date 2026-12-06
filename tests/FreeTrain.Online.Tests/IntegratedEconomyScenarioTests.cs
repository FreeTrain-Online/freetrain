using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-23: the integrated economic scenario. The P7-29 commands-built city (seed 3,
// Sunday Y1-01-01 08:00) is extended only through SessionHost commands with a
// soccer stadium by the west station, bank deposits and a loan, stock trades, a
// subsidiary purchase and sale, and stadium investment, and is run on the
// production minute across the April 1 fiscal year end to Y1-04-10 12:00.
//
// doc/parity/economy-integrated-scenario.json is the independent prediction
// (scripts/economy-integrated-scenario.py, no production imports): every economy
// journal entry, the subsidiary listings, the stock events, the games, and at each
// named milestone the six report periods per genre, cash, the bank instruments,
// the market, the subsidiaries, the stadium and the balance sheet. Its production
// inputs are only the stadium's completion minute, the city companies' completions,
// land values and removals, the parcels' land values at the milestones and the
// daily P4-P7 booking sums by operation; this test asserts each of them.
// FREETRAIN_INTEGRATED_ECONOMY_INPUTS writes them for tmp/p8-23-build-scenario.py;
// FREETRAIN_INTEGRATED_ECONOMY_OUTPUT writes the browser milestone saves.
public class IntegratedEconomyScenarioTests
{
    const long Day = GameTime.Day, Hour = GameTime.Hour;
    static long At(int day, int hour, int minute = 0) => day * Day + hour * Hour + minute;
    static RailwayProfile Rail => RailwayProfiles.Bundled;
    static CityProfile City => Rail.City!;
    static CityStructureDefinition Stadium => City.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
    // The stadium's anchor is 13 from the west station (20,21) and 32 from the east
    // station (40,21): its special listener reaches the west station only.
    internal static readonly Location Lot = new(8, 28, 2);
    internal const long Horizon = 99 * Day + 12 * Hour;          // Monday Y1-04-10 12:00
    internal const long YearEnd = 90 * Day - 1, April = 90 * Day; // Y1-03-31 23:59, Y1-04-01 00:00

    // ---- The owner's commands ---------------------------------------------------------
    // Weekday 10:30 for bank and stock commands (open 09:00-17:00, after the 10:00 minor update).
    internal sealed record Action(long Minute, string Kind, string? Id = null, long Amount = 0, int Years = 0);
    internal static readonly Action[] Actions =
    [
        new(480, "placeStadium"),
        new(At(1, 10, 30), "deposit", Amount: 2_000_000_000, Years: 1),
        new(At(1, 10, 30), "deposit", Amount: 500_000_000, Years: 3),
        new(At(1, 10, 30), "borrow", Amount: 1_500_000_000, Years: 1),
        new(At(1, 10, 30), "stockBuy", "1801", 30),
        new(At(1, 10, 30), "stockBuy", "1802", 10),
        new(At(8, 10, 30), "reinforce"),
        new(At(8, 10, 30), "publicize"),
        new(At(22, 10, 30), "subsidiaryBuy", "134"),    // the half, listed since Y1-01-17
        new(At(36, 10, 30), "repay", "3", 500_000_000),
        new(At(64, 10, 30), "repay", "3", -1),          // the whole remaining amount
        new(At(71, 10, 30), "cancelDeposit", "1"),
        new(At(92, 10, 30), "stockSell", "1801", 15),
        new(At(92, 10, 30), "stockBuy", "1942", 20),
        new(At(93, 10, 30), "subsidiarySell", "134"),
        new(At(93, 10, 30), "borrow", Amount: 300_000_000, Years: 3),
    ];

    static SessionHost Host(MixedSessionState s) => new(s, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
    internal static MixedSessionState Open(byte[] b) => SaveCodec.ReadWorld(b, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
    static EconomyQuery Quote(SnapshotMessage s, string subject, string id) => new(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, subject, id);
    static async Task Ok(SessionHost h, CommandPayload p, string what)
    {
        var r = await MixedCityScenarioTests.Send(h, p);
        Assert.True(r is AcceptedMessage, what + ": " + r);
    }

    static async Task Execute(SessionHost h, Action a)
    {
        var s = h.Snapshot();
        switch (a.Kind)
        {
            case "placeStadium":
            {
                var q = new FixedCityQuery(s.WorldEpoch, s.Mixed!.GeometryRevision, s.Tick, s.ContentVersion, "place",
                    new(Lot.X, Lot.Y, Lot.Z), new(Stadium.Reference.PackId, Stadium.Reference.ContributionId, Stadium.Reference.RecipeId), 0, 0);
                var p = h.PreviewFixedCity(q); Assert.True(p.Legal, p.Reason);
                await Ok(h, new EditFixedCityCommand(q, p.Cost), "stadium"); break;
            }
            case "deposit": await Ok(h, new DepositBankCommand(Quote(s, "bank", "1"), a.Years, a.Amount), "deposit"); break;
            case "borrow": await Ok(h, new BorrowBankCommand(Quote(s, "bank", "1"), a.Years, a.Amount), "borrow"); break;
            case "repay":
            {
                var amount = a.Amount;
                if (amount < 0)
                {
                    // BankCouterForm's full repayment: the loan's amount today.
                    var preview = h.PreviewEconomy(Quote(s, "bank", "1"));
                    amount = preview.Bank!.Loans.Single(l => l.Id == long.Parse(a.Id!, CultureInfo.InvariantCulture)).AmountToday;
                }
                await Ok(h, new RepayBankCommand(Quote(s, "bank", "1"), [long.Parse(a.Id!, CultureInfo.InvariantCulture)], amount), "repay"); break;
            }
            case "cancelDeposit":
            {
                var preview = h.PreviewEconomy(Quote(s, "bank", "1"));
                var amount = preview.Bank!.Deposits.Single(d => d.Id == long.Parse(a.Id!, CultureInfo.InvariantCulture)).AmountToday;
                await Ok(h, new CancelDepositCommand(Quote(s, "bank", "1"), [long.Parse(a.Id!, CultureInfo.InvariantCulture)], "now", amount), "cancel"); break;
            }
            case "stockBuy" or "stockSell":
            {
                var q = Quote(s, SessionHost.EconomyCompany, a.Id!);
                await Ok(h, new TradeStockCommand(q, a.Kind == "stockBuy" ? "buy" : "sell", (int)a.Amount, h.PreviewEconomy(q).Amount), a.Kind); break;
            }
            case "subsidiaryBuy" or "subsidiarySell":
            {
                var q = Quote(s, "subsidiary", a.Id!);
                await Ok(h, new TradeSubsidiaryCommand(q, a.Kind == "subsidiaryBuy" ? "buy" : "sell", h.PreviewEconomy(q).Amount), a.Kind); break;
            }
            case "reinforce" or "publicize":
            {
                var owner = s.Mixed!.Economy!.Stadiums.Single().OwnerId.ToString(CultureInfo.InvariantCulture);
                var q = Quote(s, "stadium", owner);
                await Ok(h, new InvestStadiumCommand(q, a.Kind, h.PreviewEconomy(q).Amount), a.Kind); break;
            }
            default: throw new InvalidOperationException(a.Kind);
        }
    }

    internal static async Task<MixedSessionState> Apply(MixedSessionState s, IEnumerable<Action> actions)
    {
        using var h = Host(s);
        foreach (var a in actions) await Execute(h, a);
        return Open(await MixedCityScenarioTests.Save(h));
    }

    // ---- Production run and observation -------------------------------------------------
    static readonly HashSet<string> EconomyOperations = typeof(EconomyOperations).GetFields()
        .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
    internal static string Text(long minute) { var t = new GameTime(minute); return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00} {t.HourOfDay:00}:{t.Minute:00}"; }
    static string Kind(CityStructureKind k) => k switch { CityStructureKind.Fixed => "fixed", CityStructureKind.Variable => "variable", _ => "half" };

    internal sealed class Trace
    {
        public readonly List<JsonArray> Entries = [], Listings = [], StockEvents = [], Games = [], Population = [];
        public readonly List<JsonArray> Completions = [], Reprices = [], Removals = [];
        public readonly List<(long Minute, string Operation, long Revenue, long Expenditure)> Bookings = [];
        public readonly SortedDictionary<long, byte[]> Saves = [];
        public readonly Dictionary<string, (long Minute, JsonObject Observed, JsonArray Parcels)> Milestones = [];
        public long StadiumCompleted = -1, StadiumOwner = -1, InitialCash;
    }

    // One minute's changes (after the minute ran or after a command): new journal
    // entries, company completions/reprices/removals, listings, stock event dates,
    // games and the stadium population.
    static void Observe(Trace trace, MixedSessionState before, MixedSessionState after, long minute)
    {
        var at = Text(minute);
        var a0 = before.Construction.Accounts; var a1 = after.Construction.Accounts;
        foreach (var t in a1.Transactions.Where(t => t.Sequence > a0.LastSequence))
        {
            Assert.Equal(0, t.TopUps);
            if (EconomyOperations.Contains(t.Operation)) trace.Entries.Add([at, t.Operation, t.Revenue, t.Expenditure]);
            else trace.Bookings.Add((t.AbsoluteMinute, t.Operation, t.Revenue, t.Expenditure));
        }
        var c0 = before.World.City!.State.Structures; var c1 = after.World.City!.State.Structures;
        if (c0 != c1)
        {
            var old = c0.Where(x => x.Subsidiary != null).ToDictionary(x => x.Id);
            foreach (var x in c1.Where(x => x.Subsidiary != null))
            {
                if (!old.Remove(x.Id, out var was))
                {
                    var d = City.Structure(x.Definition);
                    trace.Completions.Add([at, x.Id, Kind(d.Kind), after.World.City!.StructurePrice(x), x.Subsidiary!.TotalLandValue,
                        SubsidiaryTrading.IsOwned(after.World, x), RepricingsBefore(before, after, minute)]);
                }
                else if (was.Subsidiary!.Callback != x.Subsidiary!.Callback)
                    trace.Reprices.Add([at, x.Id, x.Subsidiary.TotalLandValue]);
            }
            foreach (var id in old.Keys.Order()) trace.Removals.Add([at, id]);
        }
        var e0 = before.World.Economy?.State; var e1 = after.World.Economy?.State;
        if (e1 == null || e0 == e1) return;
        var l0 = (e0?.Subsidiaries.Listed ?? []).Select(l => l.StructureId).ToHashSet();
        var l1 = e1.Subsidiaries.Listed.Select(l => l.StructureId).ToHashSet();
        foreach (var id in l1.Except(l0).Order()) trace.Listings.Add([at, id, "listed"]);
        foreach (var id in l0.Except(l1).Order()) trace.Listings.Add([at, id, "delisted"]);
        if (e0?.Stocks is { } s0 && e1.Stocks is { } s1)
            for (var i = 1; i < s1.NextEventDays.Length; i++)
                if (s0.NextEventDays[i] != s1.NextEventDays[i]) trace.StockEvents.Add([at, i, s1.NextEventDays[i]]);
        if (e1.Stadiums.SingleOrDefault() is { } st)
        {
            var was = e0?.Stadiums.SingleOrDefault();
            if (was == null) { trace.StadiumCompleted = minute; trace.StadiumOwner = st.OwnerId; }
            foreach (var g in st.Games.Where(g => g.Result != null && was?.Games.SingleOrDefault(o => o.Id == g.Id)?.Result == null))
                trace.Games.Add([at, g.Id, g.Opponent, g.Result!.Audience, g.Result.Score.Home, g.Result.Score.Away]);
            if (was == null || was.Base != st.Base || was.Entering != st.Entering) trace.Population.Add([at, st.Base, st.Entering]);
        }
    }

    // A completion's place among the repricings due in its minute: the clock runs
    // them by (minute, registration order), and both draw on `time-length`.
    static int RepricingsBefore(MixedSessionState before, MixedSessionState after, long minute)
    {
        var due = before.Clock.Capture().Pending.Where(p => p.DueMinute == minute).OrderBy(p => p.Order).ToArray();
        var sites = after.World.City!.State.Structures.Select(x => x.Id).ToHashSet();
        static long Site(string h) => long.Parse(h.Split('/')[2], CultureInfo.InvariantCulture);
        var completing = due.FirstOrDefault(p => CityHandlers.IsConstruction(p.HandlerId) && !sites.Contains(Site(p.HandlerId)));
        return completing == null ? 0 : due.Count(p => p.Order < completing.Order && p.HandlerId.StartsWith("city/subsidiary/", StringComparison.Ordinal));
    }

    static JsonObject Periods(AccountPeriodsRead p) => new()
    {
        ["today"] = p.Today.ToString(CultureInfo.InvariantCulture), ["yesterday"] = p.Yesterday.ToString(CultureInfo.InvariantCulture),
        ["thisMonth"] = p.ThisMonth.ToString(CultureInfo.InvariantCulture), ["lastMonth"] = p.LastMonth.ToString(CultureInfo.InvariantCulture),
        ["thisYear"] = p.ThisYear.ToString(CultureInfo.InvariantCulture), ["lastYear"] = p.LastYear.ToString(CultureInfo.InvariantCulture),
    };
    static string S(Int128 v) => v.ToString(CultureInfo.InvariantCulture);

    // Every milestone quantity the record predicts, read from production.
    internal static JsonObject Observed(MixedSessionState state)
    {
        var w = state.World; var e = w.Economy!.State; var now = state.Clock.Time;
        using var h = Host(state.Freeze());
        var report = h.AccountReport(AccountReportTests.Query(h.Snapshot()));
        var genres = new JsonObject();
        foreach (var g in Enum.GetValues<AccountGenre>())
        {
            var r = report.Genres[(int)g]; Assert.Equal(g.SourceId(), r.Genre);
            genres[g.ToString()] = new JsonObject { ["sales"] = Periods(r.Sales), ["expenditures"] = Periods(r.Expenditures) };
        }
        var bank = e.Bank;
        var sheet = BalanceSheet.Compute(state.Construction, now);
        var stadium = e.Stadiums.SingleOrDefault();
        return new JsonObject
        {
            ["cash"] = state.Construction.Accounts.Cash.ToString(CultureInfo.InvariantCulture),
            ["report"] = genres,
            ["bank"] = new JsonObject
            {
                ["loans"] = new JsonArray([.. bank.Loans.Select(l => (JsonNode)new JsonArray(l.Id, l.Principal, Text(l.StartMinute), Text(l.DueMinute), l.FixedInterest))]),
                ["deposits"] = new JsonArray([.. bank.Deposits.Select(d => (JsonNode)new JsonArray(d.Id, d.Principal, Text(d.StartMinute), Text(d.DueMinute), d.RenewAtDue))]),
                ["totalDebt"] = bank.TotalDebt, ["totalDeposit"] = bank.TotalDeposit, ["limit"] = BankCounter.DebtLimit(bank),
            },
            ["stocks"] = new JsonObject
            {
                ["nextEventDays"] = new JsonArray([.. e.Stocks!.NextEventDays.Select(d => (JsonNode)d)]),
                ["economy"] = e.Stocks.BusinessTrend.Current,
                ["companies"] = new JsonArray([.. e.Stocks.Companies.Select(c => (JsonNode)new JsonArray(c.Id, c.Price, c.Owned, c.InMarket, c.MoneySpent))]),
            },
            ["subsidiaries"] = new JsonArray([.. w.City!.State.Structures.Where(x => SubsidiaryTrading.Company(w, x.Id) != null).OrderBy(x => x.Id)
                .Select(x => { var v = SubsidiaryTrading.View(w, x); return (JsonNode)new JsonArray(x.Id, v.MarketPrice, x.Subsidiary!.TotalLandValue, v.Listed, v.Owned); })]),
            ["stadium"] = stadium == null ? null : new JsonObject
            {
                ["strength"] = stadium.Strength, ["popularity"] = stadium.Popularity,
                ["record"] = new JsonArray(stadium.Matches, stadium.Wins, stadium.Draws), ["population"] = new JsonArray(stadium.Base, stadium.Entering),
                ["fixtures"] = new JsonArray([.. stadium.Future.Select(g => (JsonNode)new JsonArray(g.Id, g.Opponent, Text(g.DateMinute)))]),
                ["past"] = new JsonArray([.. stadium.Past.Select(p => (JsonNode)p)]),
            },
            ["balanceSheet"] = new JsonObject
            {
                ["cash"] = S(sheet.Cash), ["deposits"] = S(sheet.Deposits.Amount), ["securities"] = S(sheet.Securities.Amount),
                ["subsidiaries"] = S(sheet.Subsidiaries.Amount), ["land"] = S(sheet.Land.Amount), ["trains"] = S(sheet.Trains.Amount),
                ["loans"] = S(sheet.Loans.Amount), ["assets"] = S(sheet.Assets), ["liabilities"] = S(sheet.Liabilities), ["net"] = S(sheet.Net),
            },
        };
    }
    static JsonArray Parcels(MixedSessionState s) =>
        new([.. s.World.City!.State.Properties.Select(p => (JsonNode)CityHeat.Value(s.World, p.Location))]);

    internal static readonly string[] MilestoneNames = ["opened", "firstGame", "yearEnd", "april", "horizon"];

    // Runs from a state to `until`, executing the owner's actions at their minute
    // (before the minute advances), observing every change and capturing the saves
    // at `capture` minutes (after that minute's actions).
    // A reopened save (resumed) was captured after its minute's actions.
    internal static async Task<MixedSessionState> Run(MixedSessionState s, long until, Trace? trace, ISet<long> capture,
        Func<MixedSessionState, long?>? milestone = null, bool resumed = false)
    {
        var from = s.Clock.Time.AbsoluteMinute;
        while (true)
        {
            var t = s.Clock.Time.AbsoluteMinute;
            var due = resumed && t == from ? [] : Actions.Where(a => a.Minute == t).ToArray();
            if (due.Length > 0)
            {
                var after = await Apply(s, due);
                if (trace != null) Observe(trace, s, after, t);
                s = after;
            }
            if (capture.Contains(t) && trace != null) trace.Saves[t] = SaveCodec.Write(s);
            if (t >= until) return s;
            var before = trace == null ? null : s.Freeze();
            s.AdvanceOneMinute();
            if (trace != null)
            {
                Observe(trace, before!, s, t + 1);
                if (milestone?.Invoke(s) is { } m && !capture.Contains(m)) { capture.Add(m); capture.Add(m - Day); }
            }
        }
    }

    internal static readonly Lazy<Task<Trace>> Traced = new(async () =>
    {
        var trace = new Trace();
        var s = Open(await MixedCityScenarioTests.Constructed.Value);
        trace.InitialCash = s.Construction.Accounts.InitialCash;
        // The constructed city's own bookings and companies, as of minute 480.
        foreach (var t in s.Construction.Accounts.Transactions)
        {
            Assert.DoesNotContain(t.Operation, EconomyOperations);
            trace.Bookings.Add((t.AbsoluteMinute, t.Operation, t.Revenue, t.Expenditure));
        }
        foreach (var x in s.World.City!.State.Structures.Where(x => x.Subsidiary != null))
            trace.Completions.Add([Text(480), x.Id, Kind(City.Structure(x.Definition).Kind), s.World.City.StructurePrice(x), x.Subsidiary!.TotalLandValue,
                SubsidiaryTrading.IsOwned(s.World, x), 0]);
        var capture = new HashSet<long> { At(1, 10, 30), At(0, 10, 30), YearEnd, YearEnd - Day, April, April - Day, Horizon, Horizon - Day };
        // The audience has returned three hours after the first game.
        long? first = null;
        long? FirstGame(MixedSessionState x) => first ??= x.World.Economy?.State.Stadiums.SingleOrDefault() is { } st ? st.Games.Min(g => g.DateMinute) + 3 * Hour : null;
        s = await Run(s, Horizon, trace, capture, FirstGame);
        foreach (var (name, minute) in MilestoneNames.Zip(new[] { At(1, 10, 30), first!.Value, YearEnd, April, Horizon }))
        {
            var state = Open(trace.Saves[minute]);
            trace.Milestones[name] = (minute, Observed(state), Parcels(state));
        }
        return trace;
    });

    static JsonArray Rows(IEnumerable<JsonArray> rows) => new([.. rows.Select(r => (JsonNode)r.DeepClone())]);
    // P4-P7 bookings summed by day and operation; a milestone's day is split into the
    // part at or before the milestone minute (0) and the part after it (1).
    static JsonArray DaySums(Trace t)
    {
        var cuts = t.Milestones.Values.ToDictionary(m => m.Minute / Day, m => m.Minute);
        var sums = new SortedDictionary<(long Day, int Part, string Operation), (long Revenue, long Expenditure)>();
        foreach (var b in t.Bookings)
        {
            var day = b.Minute / Day;
            var key = (day, cuts.TryGetValue(day, out var cut) && b.Minute > cut ? 1 : 0, b.Operation);
            sums.TryGetValue(key, out var sum);
            sums[key] = (sum.Revenue + b.Revenue, sum.Expenditure + b.Expenditure);
        }
        return new([.. sums.Select(s => (JsonNode)new JsonArray(s.Key.Day, s.Key.Part, s.Key.Operation, s.Value.Revenue, s.Value.Expenditure))]);
    }
    // The chosen scenario: the owner's actions and the P7-29 formations' purchases.
    internal static JsonObject Scenario(MixedSessionState constructed) => new()
    {
        ["actions"] = new JsonArray([.. Actions.Select(a => (JsonNode)new JsonObject
            { ["at"] = Text(a.Minute), ["kind"] = a.Kind, ["id"] = a.Id, ["amount"] = a.Amount, ["years"] = a.Years })]),
        ["fleet"] = new JsonArray([.. constructed.Fleet!.Trains.Select(x => (JsonNode)new JsonObject
            { ["contributionId"] = x.Definition.ContributionId, ["cars"] = x.Cars.Length, ["purchasedAt"] = Text(x.PurchaseMinute!.Value) })]),
    };
    internal static JsonObject Inputs(Trace t) => new()
    {
        ["initialCash"] = t.InitialCash,
        ["stadium"] = new JsonObject { ["completedAt"] = Text(t.StadiumCompleted), ["ownerId"] = t.StadiumOwner },
        ["companies"] = new JsonObject { ["completions"] = Rows(t.Completions), ["reprices"] = Rows(t.Reprices), ["removals"] = Rows(t.Removals) },
        ["bookings"] = DaySums(t),
        ["parcels"] = new JsonObject([.. t.Milestones.Select(m => KeyValuePair.Create(m.Key, (JsonNode?)m.Value.Parcels.DeepClone()))]),
    };
    internal static JsonObject Production(Trace t) => new()
    {
        ["entries"] = Rows(t.Entries), ["listings"] = Rows(t.Listings), ["stockEvents"] = Rows(t.StockEvents),
        ["games"] = Rows(t.Games), ["population"] = Rows(t.Population),
        ["milestones"] = new JsonArray([.. MilestoneNames.Select(n => (JsonNode)new JsonObject
            { ["name"] = n, ["at"] = Text(t.Milestones[n].Minute), ["observed"] = t.Milestones[n].Observed.DeepClone() })]),
    };

    static JsonObject Record() => JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Economy/economy-integrated-scenario.json")))!.AsObject();
    static void Same(JsonNode? expected, JsonNode? actual, string what) =>
        Assert.True(JsonNode.DeepEquals(expected, actual), $"{what}\nrecord:     {expected?.ToJsonString()[..Math.Min(2000, expected.ToJsonString().Length)]}\nproduction: {actual?.ToJsonString()[..Math.Min(2000, actual.ToJsonString().Length)]}");

    [Fact]
    public async Task Production_equals_the_independent_prediction_at_every_economy_entry_event_and_milestone()
    {
        var t = await Traced.Value;
        if (Environment.GetEnvironmentVariable("FREETRAIN_INTEGRATED_ECONOMY_INPUTS") is { } path)
        {
            File.WriteAllText(path, Inputs(t).ToJsonString());
            File.WriteAllText(path + ".production.json", Production(t).ToJsonString());
            File.WriteAllText(path + ".scenario.json", Scenario(Open(await MixedCityScenarioTests.Constructed.Value)).ToJsonString());
        }
        var record = Record(); var inputs = record["inputs"]!;
        // The chosen scenario is this test's: seed, start, horizon, actions, fleet, stadium lot.
        Assert.Equal((MixedCityScenarioTests.Seed, Text(480), Text(Horizon)),
            (inputs["seed"]!.GetValue<int>(), inputs["start"]!.GetValue<string>(), inputs["horizon"]!.GetValue<string>()));
        Assert.Equal((Text(At(1, 10, 30)), Text(YearEnd), Text(April)),
            (inputs["milestones"]!["opened"]!.GetValue<string>(), inputs["milestones"]!["yearEnd"]!.GetValue<string>(), inputs["milestones"]!["april"]!.GetValue<string>()));
        var scenario = Scenario(Open(await MixedCityScenarioTests.Constructed.Value));
        Same(inputs["actions"], scenario["actions"], "actions");
        Same(inputs["fleet"], scenario["fleet"], "fleet");
        Assert.Equal([Lot.X, Lot.Y, Lot.Z], inputs["stadium"]!["anchor"]!.AsArray().Select(v => v!.GetValue<int>()));
        // The production inputs are what this run produced.
        var produced = Inputs(t);
        foreach (var key in new[] { "initialCash", "stadium", "companies", "bookings", "parcels" })
            Same(inputs["production"]![key], produced[key], "production input " + key);
        // Everything else is the model's: every economy journal entry in order, the
        // listings, stock event dates, games, stadium population and the milestones.
        var production = Production(t);
        foreach (var key in new[] { "entries", "listings", "stockEvents", "games", "population" })
            Same(record[key], production[key], key);
        foreach (var (expected, actual) in record["milestones"]!.AsArray().Zip(production["milestones"]!.AsArray()))
        {
            var name = expected!["name"]!.GetValue<string>();
            Assert.Equal(expected["at"]!.GetValue<string>(), actual!["at"]!.GetValue<string>());
            foreach (var (key, value) in expected["observed"]!.AsObject())
                Same(value, actual["observed"]![key], $"{name} {key}");
        }
        Assert.Equal(MilestoneNames, record["milestones"]!.AsArray().Select(m => m!["name"]!.GetValue<string>()));
        // The fiscal year closes at April 1 00:00: each genre's year becomes last year.
        var m = record["milestones"]!.AsArray().ToDictionary(x => x!["name"]!.GetValue<string>(), x => x!["observed"]!["report"]!);
        foreach (var g in Enum.GetValues<AccountGenre>())
            foreach (var side in new[] { "sales", "expenditures" })
                Assert.Equal(m["yearEnd"][g.ToString()]![side]!["thisYear"]!.GetValue<string>(), m["april"][g.ToString()]![side]!["lastYear"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_stadium_serves_only_the_west_station_and_its_crowd_reaches_its_demand()
    {
        var t = await Traced.Value;
        var s = Open(t.Saves[Horizon]); var stations = s.World.Stations!;
        var west = stations.Buildings.Single(b => b.Location == new Location(20, 21, 2));
        var listener = stations.Listeners.Single(l => l.ProviderId == t.StadiumOwner);
        Assert.Equal([west.Id], listener.Stations.AsEnumerable());
        Assert.Equal(new JsonArray(west.Location.X, west.Location.Y, west.Location.Z).ToJsonString(), Record()["inputs"]!["stadium"]!["servedStation"]!.ToJsonString());
        // Each game's returning crowd (Base = audience / 3) is the special listener's
        // population between +1 h and +3 h, and the west station's fares follow it.
        var games = t.Games.Select(g => (Minute: Minute(g[0]!.GetValue<string>()), Audience: g[3]!.GetValue<int>())).ToArray();
        Assert.Equal(5, games.Length);
        foreach (var (minute, audience) in games)
        {
            Assert.Contains(t.Population, p => p[0]!.GetValue<string>() == Text(minute + Hour) && p[1]!.GetValue<int>() == audience / 3);
            Assert.Contains(t.Population, p => p[0]!.GetValue<string>() == Text(minute + 3 * Hour) && p[1]!.GetValue<int>() == StadiumState.BaseAudience);
        }
    }
    static long Minute(string text)
    {
        var p = text.Split(' ', '-', ':'); int[] days = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
        return (int.Parse(p[0][1..], CultureInfo.InvariantCulture) - 1) * GameTime.Year + (days[int.Parse(p[1], CultureInfo.InvariantCulture) - 1] +
            int.Parse(p[2], CultureInfo.InvariantCulture) - 1) * Day + int.Parse(p[3], CultureInfo.InvariantCulture) * Hour + int.Parse(p[4], CultureInfo.InvariantCulture);
    }

    // Each milestone's twin reopens the save one day earlier and replays the same
    // commands: its bytes equal the uninterrupted run's. Every milestone save reopens
    // exactly. FREETRAIN_INTEGRATED_ECONOMY_OUTPUT writes the browser's saves.
    [Fact]
    public async Task Milestone_twins_reopened_a_day_earlier_are_byte_identical()
    {
        var t = await Traced.Value;
        foreach (var name in MilestoneNames)
        {
            var minute = t.Milestones[name].Minute;
            var expected = t.Saves[minute];
            Assert.Equal(expected, SaveCodec.Write(Open(expected)));
            var twin = await Run(Open(t.Saves[minute - Day]), minute, null, new HashSet<long>(), resumed: true);
            Assert.True(expected.AsSpan().SequenceEqual(SaveCodec.Write(twin)), name + " twin differs");
        }
        if (Environment.GetEnvironmentVariable("FREETRAIN_INTEGRATED_ECONOMY_OUTPUT") is { } path)
        {
            File.WriteAllBytes(path, t.Saves[YearEnd]);
            File.WriteAllBytes(path + ".april.json", t.Saves[April]);
            File.WriteAllBytes(path + ".horizon.json", t.Saves[Horizon]);
        }
    }
}
