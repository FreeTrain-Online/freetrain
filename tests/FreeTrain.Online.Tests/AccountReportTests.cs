using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-06 sales report (AccountSummaryWindow): the read-only session observation of
// HistoryAt(now) per genre, current cash and the bank debt total (ECON-D005).
public class AccountReportTests
{
    const long Day = GameTime.Day;
    static readonly int[] MonthDays = [31,28,31,30,31,30,31,31,30,31,30,31];
    internal static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-fixtures.json")));
    internal static MixedSessionState Railway() => SaveCodec.ReadWorld(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Saves/mixed-v13.json")),
        TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    internal static SessionHost Host(MixedSessionState s) => new(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    internal static AccountReportQuery Query(SnapshotMessage s, bool latest = false) => new(s.WorldEpoch,s.Revision,s.Tick,latest);
    static AccountReportRead Report(SessionHost h) => h.AccountReport(Query(h.Snapshot()));
    static string Json(AccountReportRead r) => JsonSerializer.Serialize(r,WireJson.CreateOptions());
    internal static async Task<byte[]> Save(SessionHost h) { var task = h.CaptureSave(); h.Pump(0); return await task; }
    internal static async Task<WireMessage> Send(SessionHost h, CommandPayload payload)
    { var task = h.Enqueue(new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }

    // Fixture instants "Y1-04-01 08:00" on the port calendar (365-day years).
    internal static long Minute(string at)
    {
        var y = int.Parse(at[1..at.IndexOf('-')]); var parts = at[(at.IndexOf('-')+1)..].Split(' ','-',':').Select(int.Parse).ToArray();
        return (y-1)*GameTime.Year + (MonthDays.Take(parts[0]-1).Sum() + parts[1]-1)*Day + parts[2]*60 + parts[3];
    }
    internal static long Get(JsonElement periods, string period, string? field = null) =>
        field == null ? periods.GetProperty(period).GetInt64() : periods.GetProperty(period).GetProperty(field).GetInt64();

    // A railway world carrying exactly these calls (one revision each) and a
    // clock at `at`; bookings after `at` are not yet made.
    internal static SessionHost At(IEnumerable<(long Minute, AccountCall Call)> bookings, long at)
    {
        var s = Railway(); var w = s.World; var calls = bookings.Where(b => b.Minute <= at).ToArray();
        while (w.Revision < calls.Length) w = w.Replace(w.Revision,w.Terrain,w.Spatial.Capture(),w.Voxels,w.Slopes);
        var accounts = new ConstructionAccounts();
        for (var i = 0; i < calls.Length; i++) accounts = accounts.Post([calls[i].Call],i+1,new(calls[i].Minute),"fixture");
        return Host(new(new(w,accounts),s.Provenance,clock:new(at,0,[]),revision:w.Revision));
    }

    [Fact]
    public void Every_P8_02_recorder_and_report_instant_reads_back_exactly_through_the_session()
    {
        using var doc = Fixtures(); var groups = doc.RootElement.GetProperty("groups"); var checkedInstants = 0;
        // Recorders: one recorder; book it as railway sales and check the empty expenditure side too.
        foreach (var c in groups.GetProperty("recorders").GetProperty("cases").EnumerateArray())
        {
            var input = c.GetProperty("input");
            var bookings = input.GetProperty("bookings").EnumerateArray()
                .Select(b => (Minute(b.GetProperty("at").GetString()!),AccountCall.Revenue(b.GetProperty("amount").GetInt64(),AccountGenre.RailService))).ToArray();
            foreach (var snapshot in c.GetProperty("expected").GetProperty("snapshots").EnumerateArray())
            {
                var at = Minute(snapshot.GetProperty("at").GetString()!);
                using var host = At(bookings,at); var report = Report(host);
                var rail = report.Genres[0];
                Assert.Equal(AccountGenre.RailService.SourceId(),rail.Genre);
                Assert.Equal(new AccountPeriodsRead(Get(snapshot,"today"),Get(snapshot,"yesterday"),Get(snapshot,"thisMonth"),
                    Get(snapshot,"lastMonth"),Get(snapshot,"thisYear"),Get(snapshot,"lastYear")),rail.Sales);
                Assert.Equal(new AccountPeriodsRead(0,0,0,0,0,0),rail.Expenditures);
                Assert.Equal(at,report.ObservedMinute); checkedInstants++;
            }
        }
        // Reports: every displayed row, all six periods, sales and expenditures (balance is the client's difference).
        foreach (var c in groups.GetProperty("reports").GetProperty("cases").EnumerateArray())
        {
            var input = c.GetProperty("input");
            var bookings = input.GetProperty("bookings").EnumerateArray().Select(b =>
            {
                var genre = AccountGenres.FromSourceId(b.GetProperty("genre").GetString()!); var amount = b.GetProperty("amount").GetInt64();
                return (Minute(b.GetProperty("at").GetString()!),b.GetProperty("kind").GetString() == "earn" ? AccountCall.Revenue(amount,genre) : AccountCall.Spend(amount,genre));
            }).ToArray();
            using var host = At(bookings,Minute(input.GetProperty("at").GetString()!)); var report = Report(host);
            Assert.Equal(Enum.GetValues<AccountGenre>().Select(g => g.SourceId()),report.Genres.Select(g => g.Genre));
            foreach (var row in c.GetProperty("expected").GetProperty("rows").EnumerateArray())
            {
                var actual = report.Genres.Single(g => g.Genre == row.GetProperty("genre").GetString());
                var periods = row.GetProperty("periods");
                Assert.Equal(new AccountPeriodsRead(Get(periods,"today","sales"),Get(periods,"yesterday","sales"),Get(periods,"thisMonth","sales"),
                    Get(periods,"lastMonth","sales"),Get(periods,"thisYear","sales"),Get(periods,"lastYear","sales")),actual.Sales);
                Assert.Equal(new AccountPeriodsRead(Get(periods,"today","expenditures"),Get(periods,"yesterday","expenditures"),Get(periods,"thisMonth","expenditures"),
                    Get(periods,"lastMonth","expenditures"),Get(periods,"thisYear","expenditures"),Get(periods,"lastYear","expenditures")),actual.Expenditures);
                foreach (var period in new[] { "today","yesterday","thisMonth","lastMonth","thisYear","lastYear" })
                    Assert.Equal(Get(periods,period,"balance"),Get(periods,period,"sales")-Get(periods,period,"expenditures"));
            }
            Assert.Equal(ConstructionAccounts.DefaultInitialCash+bookings.Sum(b => b.Item2.Earn ? b.Item2.Amount : -b.Item2.Amount),report.Cash);
            Assert.Equal(bookings.Length,report.JournalCursor); checkedInstants++;
        }
        Assert.Equal(groups.GetProperty("recorders").GetProperty("cases").EnumerateArray().Sum(c => c.GetProperty("expected").GetProperty("snapshots").GetArrayLength())
            + groups.GetProperty("reports").GetProperty("cases").GetArrayLength(),checkedInstants);
    }

    [Fact]
    public async Task Report_is_read_only_fenced_by_epoch_and_revision_and_rolls_over_on_a_real_step()
    {
        // The railway fixture: one 18,000,000,000 spend rescued once by a 10^10 top-up.
        var railway = Railway(); var lastMinute = railway.Construction.Accounts.Transactions[^1].AbsoluteMinute;
        var midnight = (lastMinute / Day + 1) * Day;
        var s = new MixedSessionState(railway.Construction,railway.Provenance,clock:new(midnight-1,0,[]),revision:railway.Revision);
        using var host = Host(s); var original = await Save(host); var snapshot = host.Snapshot();
        var report = host.AccountReport(Query(snapshot));
        Assert.Equal((7_000_000_000L,0L),(report.Cash,report.Debts));
        Assert.Equal(18_000_000_000,report.Genres[0].Expenditures.Today);
        // Top-ups add funds but never sales (source transact versus history.earn).
        Assert.All(report.Genres,g => Assert.Equal(new AccountPeriodsRead(0,0,0,0,0,0),g.Sales));
        Assert.Equal(railway.Construction.Accounts.LastSequence,report.JournalCursor);
        Assert.Equal(original,await Save(host));
        // Fences: exact unless latest; never ahead of the session; the epoch must match.
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.AccountReport(Query(snapshot) with { ExpectedMinute = snapshot.Tick+1 })).Message);
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.AccountReport(Query(snapshot) with { ExpectedRevision = snapshot.Revision+1, Latest = true })).Message);
        Assert.Equal("staleEpoch",Assert.Throws<InvalidOperationException>(() => host.AccountReport(Query(snapshot) with { ExpectedWorldEpoch = snapshot.WorldEpoch+1 })).Message);
        Assert.Throws<ArgumentException>(() => host.AccountReport(Query(snapshot) with { ExpectedMinute = -1 }));
        Assert.Throws<ArgumentException>(() => host.AccountReport(Query(snapshot) with { ExpectedWorldEpoch = 0 }));
        // One Step crosses midnight: lazy rollover, no booking and no stored change.
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.AccountReport(Query(snapshot))).Message);
        var rolled = host.AccountReport(Query(snapshot,latest:true));
        Assert.Equal(midnight,rolled.ObservedMinute);Assert.Equal(report.JournalCursor,rolled.JournalCursor);
        var rail = rolled.Genres[0].Expenditures;
        Assert.Equal((0L,18_000_000_000L),(rail.Today,rail.Yesterday));
        // The month and fiscal year keep it unless midnight closed them too.
        var date = new GameTime(midnight);
        Assert.Equal(date.DayOfMonth == 1 ? 0 : 18_000_000_000,rail.ThisMonth);
        Assert.Equal(date.DayOfMonth == 1 ? 18_000_000_000 : 0,rail.LastMonth);
        Assert.Equal(Json(rolled),Json(host.AccountReport(Query(host.Snapshot())) with { Query = rolled.Query }));
        // Reopen reproduces the observation exactly.
        var saved = await Save(host);
        using var reopened = Host(SaveCodec.ReadWorld(saved,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!);
        var again = reopened.AccountReport(Query(reopened.Snapshot()));
        Assert.Equal(Json(rolled with { Query = again.Query }),Json(again));
    }

    // The live-booking browser workflow sends investStadium over the socket: its
    // shape must pass the network check so the session can name any refusal.
    [Fact]
    public void Socket_shape_check_admits_economy_commands_for_session_review()
    {
        EconomyQuery q = new(1,2,3,ProtocolIdentity.MixedContent,"stadium","5");
        CommandMessage Message(CommandPayload p) => new("invest",1,p);
        Assert.True(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new InvestStadiumCommand(q,"reinforce",10_000_000))));
        // Unknown subjects and actions reach the session, which rejects them as invalidInput.
        Assert.True(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new InvestStadiumCommand(q with { Subject = "loan" },"bribe",0))));
        Assert.False(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new InvestStadiumCommand(null!,"reinforce",0))));
        Assert.False(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new InvestStadiumCommand(q,"reinforce",-1))));
        Assert.False(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new InvestStadiumCommand(q with { ExpectedMinute = -1 },"reinforce",0))));
        // P8-09 tradeSubsidiary: the same shape rules; the session reviews the rest.
        var s = q with { Subject = "subsidiary", Id = "2" };
        Assert.True(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new TradeSubsidiaryCommand(s,"buy",123_456_789))));
        Assert.True(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new TradeSubsidiaryCommand(s,"lease",0))));
        Assert.False(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new TradeSubsidiaryCommand(null!,"buy",0))));
        Assert.False(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new TradeSubsidiaryCommand(s,null!,0))));
        Assert.False(FreeTrain.Online.Server.NetworkEndpoints.Valid(Message(new TradeSubsidiaryCommand(s,"sell",-1))));
    }

    [Fact]
    public async Task Economy_receipts_and_bank_debts_read_in_their_source_genres()
    {
        var s = EconomyPersistenceTests.Fixture();
        using var host = Host(s); var original = await Save(host);
        var report = Report(host); var economy = s.World.Economy!.State;
        // ECON-D005: the bank's outstanding-loan total, not the always-zero core Debt.
        Assert.Equal(economy.Bank.TotalDebt,report.Debts);Assert.NotEqual(0,report.Debts);
        Assert.Equal(s.Construction.Accounts.Cash,report.Cash);
        var others = report.Genres[(int)AccountGenre.Others]; var team = report.Genres[(int)AccountGenre.SoccerTeam];
        Assert.Equal(economy.Bank.Loans.Sum(l => l.Principal),others.Sales.Today);
        Assert.Equal(economy.Bank.Deposits.Sum(d => d.Principal),others.Expenditures.Today);
        Assert.Equal(330_000_000,team.Expenditures.Today);Assert.Equal(0,team.Sales.Today);
        Assert.Equal(original,await Save(host));
        // A world without economy state has no bank and no debts.
        using var railway = Host(Railway());
        Assert.Equal(0,Report(railway).Debts);
    }

    // Production P4-P7 callers through the report: every genre equals its
    // journal sum, the edge-exit fare precedes the same move's operating expense,
    // and the P5 resale and P7 land trade land in their source genres.
    [Fact]
    public void Production_bookings_appear_in_their_source_genres_with_fares_before_same_move_expense()
    {
        static void Matches(MixedSessionState s, AccountReportRead r)
        {
            var today = s.Clock.Time.AbsoluteMinute / Day;
            foreach (var genre in Enum.GetValues<AccountGenre>())
            {
                var entries = s.Construction.Accounts.Transactions.Where(t => t.Genre == genre && t.AbsoluteMinute / Day == today).ToArray();
                Assert.Equal(entries.Sum(t => t.Revenue),r.Genres[(int)genre].Sales.Today);
                Assert.Equal(entries.Sum(t => t.Expenditure),r.Genres[(int)genre].Expenditures.Today);
            }
            Assert.Equal(s.Construction.Accounts.Cash,r.Cash);
        }
        // P5 edge exit: the fare is earned, then the same move's expense is spent.
        var fare = FleetMovementTests.OutsideSession(); fare.AdvanceOneMinute();
        var move = fare.Construction.Accounts.Transactions;
        Assert.Equal(("trainMove",AccountGenre.RailService,0L),(move[0].Operation,move[0].Genre,move[0].Expenditure));
        Assert.True(move[0].Revenue > 0);Assert.Equal((AccountGenre.RailService,0L),(move[1].Genre,move[1].Revenue));
        Assert.Equal(move[0].WorldRevision,move[1].WorldRevision);Assert.True(move[0].Sequence < move[1].Sequence);
        using (var h = Host(fare))
        {
            var r = Report(h); Matches(fare,r);
            Assert.Equal((move[0].Revenue,move[1].Expenditure),(r.Genres[0].Sales.Today,r.Genres[0].Expenditures.Today));
        }
        // P5 purchase and resale: both railway.
        var trade = FleetTradingTests.Buy(FleetTradingTests.Session());
        trade = FleetTrading.Commit(trade,FleetTrading.QuoteSale(trade,trade.Fleet!.Trains[0].Id));
        using (var h = Host(trade))
        {
            var r = Report(h); Matches(trade,r);
            Assert.True(r.Genres[0].Sales.Today > 0);Assert.True(r.Genres[0].Expenditures.Today > 0);
        }
        // P7 land purchase and sale: subsidiaries.
        var land = LandTradingTests.Trade(LandTradingTests.Fixture());
        land = LandTradingTests.Trade(land,"sell");
        using (var h = Host(land))
        {
            var r = Report(h); Matches(land,r);
            var subsidiaries = r.Genres[(int)AccountGenre.Subsidiaries];
            Assert.True(subsidiaries.Sales.Today > 0);Assert.True(subsidiaries.Expenditures.Today > 0);
            Assert.Equal(0,r.Genres[0].Sales.Today);
        }
    }
}
