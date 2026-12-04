using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;
using static FreeTrain.Online.Tests.AccountReportTests;

namespace FreeTrain.Online.Tests;

// P8-07 daily and monthly histories (HistoryViewDays/HistoryViewMonths): the
// read-only session observation of each genre's visible dayAgo[0..30] and
// monthAgo[0..11] windows at the current minute.
public class AccountHistoryTests
{
    const long Day = GameTime.Day;
    static AccountHistoryReportRead History(SessionHost h, bool latest = false) => h.AccountHistoryReport(Query(h.Snapshot(),latest));
    static string Json(AccountHistoryReportRead r) => JsonSerializer.Serialize(r,WireJson.CreateOptions());
    static long[] Longs(JsonElement e) => [.. e.EnumerateArray().Select(v => v.GetInt64())];
    static AccountWindowsRead Windows(AccountRecorder r) => new([.. r.DayAgo.Take(31)],[.. r.MonthAgo.Take(12)]);
    static void Same(AccountWindowsRead expected, AccountWindowsRead actual)
    { Assert.Equal(expected.DaysAgo,actual.DaysAgo); Assert.Equal(expected.MonthsAgo,actual.MonthsAgo); }

    [Fact]
    public void Every_P8_02_window_reads_back_exactly_with_the_hidden_slots_withheld()
    {
        using var doc = Fixtures(); var groups = doc.RootElement.GetProperty("groups"); var checkedInstants = 0;
        // Recorders: the 31/12 visible slots of one railway sales recorder; the hidden
        // 32nd/13th values are not on the wire even when they are non-zero.
        var hiddenSeen = 0;
        foreach (var c in groups.GetProperty("recorders").GetProperty("cases").EnumerateArray())
        {
            var bookings = c.GetProperty("input").GetProperty("bookings").EnumerateArray()
                .Select(b => (Minute(b.GetProperty("at").GetString()!),AccountCall.Revenue(b.GetProperty("amount").GetInt64(),AccountGenre.RailService))).ToArray();
            foreach (var snapshot in c.GetProperty("expected").GetProperty("snapshots").EnumerateArray())
            {
                var at = Minute(snapshot.GetProperty("at").GetString()!);
                using var host = At(bookings,at); var history = History(host);
                Assert.Equal(Enum.GetValues<AccountGenre>().Select(g => g.SourceId()),history.Genres.Select(g => g.Genre));
                var rail = history.Genres[0];
                Assert.Equal(Longs(snapshot.GetProperty("daysAgo")),rail.Sales.DaysAgo);
                Assert.Equal(Longs(snapshot.GetProperty("monthsAgo")),rail.Sales.MonthsAgo);
                Assert.All(history.Genres.SelectMany(g => new[] { g.Sales, g.Expenditures }),w => Assert.Equal((31,12),(w.DaysAgo.Length,w.MonthsAgo.Length)));
                Assert.All(rail.Expenditures.DaysAgo.Concat(rail.Expenditures.MonthsAgo),v => Assert.Equal(0,v));
                if (snapshot.GetProperty("hiddenDayAgo").GetInt64() != 0 || snapshot.GetProperty("hiddenMonthAgo").GetInt64() != 0) hiddenSeen++;
                Assert.Equal((at,bookings.Count(b => b.Item1 <= at)),(history.ObservedMinute,(int)history.JournalCursor)); checkedInstants++;
            }
        }
        Assert.True(hiddenSeen >= 3);
        // Reports: each displayed row's 31/12 columns in the case's Sales/Expenditures/Balance mode.
        foreach (var c in groups.GetProperty("reports").GetProperty("cases").EnumerateArray())
        {
            var input = c.GetProperty("input"); var mode = input.GetProperty("mode").GetString();
            var bookings = input.GetProperty("bookings").EnumerateArray().Select(b =>
            {
                var genre = AccountGenres.FromSourceId(b.GetProperty("genre").GetString()!); var amount = b.GetProperty("amount").GetInt64();
                return (Minute(b.GetProperty("at").GetString()!),b.GetProperty("kind").GetString() == "earn" ? AccountCall.Revenue(amount,genre) : AccountCall.Spend(amount,genre));
            }).ToArray();
            using var host = At(bookings,Minute(input.GetProperty("at").GetString()!)); var history = History(host);
            foreach (var row in c.GetProperty("expected").GetProperty("rows").EnumerateArray())
            {
                var g = history.Genres.Single(x => x.Genre == row.GetProperty("genre").GetString());
                long[] Column(long[] sales, long[] spend) => mode switch
                {
                    "sales" => sales, "expenditures" => spend, "balance" => [.. sales.Zip(spend,(a,b) => a-b)],
                    _ => throw new InvalidDataException(mode)
                };
                Assert.Equal(Longs(row.GetProperty("daysAgo")),Column(g.Sales.DaysAgo,g.Expenditures.DaysAgo));
                Assert.Equal(Longs(row.GetProperty("monthsAgo")),Column(g.Sales.MonthsAgo,g.Expenditures.MonthsAgo));
            }
            checkedInstants++;
        }
        Assert.Equal(groups.GetProperty("recorders").GetProperty("cases").EnumerateArray().Sum(c => c.GetProperty("expected").GetProperty("snapshots").GetArrayLength())
            + groups.GetProperty("reports").GetProperty("cases").GetArrayLength(),checkedInstants);
    }

    // The shared protocol fixture is the session's own observation of P8-02
    // report-balance at Y1-05-01 10:00 (authored independently by the P8-07 worksheet).
    [Fact]
    public void Shared_contract_fixture_is_the_session_observation_of_report_balance()
    {
        using var doc = Fixtures();
        var c = doc.RootElement.GetProperty("groups").GetProperty("reports").GetProperty("cases").EnumerateArray().Single(x => x.GetProperty("id").GetString() == "report-balance");
        var input = c.GetProperty("input");
        var bookings = input.GetProperty("bookings").EnumerateArray().Select(b =>
        {
            var genre = AccountGenres.FromSourceId(b.GetProperty("genre").GetString()!); var amount = b.GetProperty("amount").GetInt64();
            return (Minute(b.GetProperty("at").GetString()!),b.GetProperty("kind").GetString() == "earn" ? AccountCall.Revenue(amount,genre) : AccountCall.Spend(amount,genre));
        }).ToArray();
        using var host = At(bookings,Minute(input.GetProperty("at").GetString()!)); var observed = History(host);
        var shared = JsonSerializer.Deserialize<AccountHistoryReportRead>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures/account-history.json")),WireJson.CreateOptions())!;
        Assert.Equal((shared.JournalCursor,shared.ObservedMinute),(observed.JournalCursor,observed.ObservedMinute));
        foreach (var (a,b) in shared.Genres.Zip(observed.Genres))
        { Assert.Equal(a.Genre,b.Genre); Same(a.Sales,b.Sales); Same(a.Expenditures,b.Expenditures); }
    }

    // Done criterion: values after Compact() equal the uncompacted ledger. Fourteen
    // months of daily bookings in every genre overflow the 8,192-entry journal, so
    // most of the windows come from the folded baseline.
    [Fact]
    public async Task Windows_after_compaction_equal_the_uncompacted_ledger_and_reopen_exactly()
    {
        var s = Railway(); var w = s.World; const int Days = 430; var genres = Enum.GetValues<AccountGenre>();
        var full = new ConstructionAccounts(); var start = Minute("Y1-04-01 00:00");
        for (var d = 0; d < Days; d++)
        {
            // One revision per day: 22 ordered calls across all genres, earn and spend.
            var calls = Enumerable.Range(0,22).Select(i => i % 2 == 0
                ? AccountCall.Revenue(1_000 + d * 7 + i,genres[i / 2 % genres.Length])
                : AccountCall.Spend(300 + d * 3 + i,genres[(i / 2 + 1) % genres.Length]));
            full = full.Post(calls,d + 1,new(start + d * Day + 12 * 60),"fixture");
        }
        while (w.Revision < Days) w = w.Replace(w.Revision,w.Terrain,w.Spatial.Capture(),w.Voxels,w.Slopes);
        var compacted = full.Compact();
        Assert.Equal(Days * 22,full.Transactions.Length);Assert.NotNull(compacted.Baseline);
        Assert.Equal(ConstructionAccounts.JournalWindow,compacted.Transactions.Length);
        var now = start + (Days - 1) * Day + 23 * 60 + 59;
        using var host = Host(new(new(w,compacted),s.Provenance,clock:new(now,0,[]),revision:w.Revision));
        void Matches(AccountHistoryReportRead read)
        {
            var expected = full.HistoryAt(new(read.ObservedMinute));
            foreach (var g in genres)
            {
                Same(Windows(expected[g].Sales),read.Genres[(int)g].Sales);
                Same(Windows(expected[g].Expenditures),read.Genres[(int)g].Expenditures);
            }
            Assert.Equal(full.LastSequence,read.JournalCursor);
        }
        var before = History(host); Matches(before);
        // Every month slot and every day slot is populated in some genre.
        Assert.All(Enumerable.Range(0,12),i => Assert.Contains(before.Genres,g => g.Sales.MonthsAgo[i] > 0));
        Assert.All(Enumerable.Range(0,31),i => Assert.Contains(before.Genres,g => g.Expenditures.DaysAgo[i] > 0));
        // A real Step across midnight rolls the compacted history lazily, still equal.
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        var rolled = History(host); Assert.Equal(now + 1,rolled.ObservedMinute); Matches(rolled);
        Assert.Equal(before.Genres[0].Sales.DaysAgo[..30],rolled.Genres[0].Sales.DaysAgo[1..]);
        // Reopen reproduces the observation exactly.
        var saved = await Save(host);
        using var reopened = Host(SaveCodec.ReadWorld(saved,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!);
        var again = History(reopened);
        Assert.Equal(Json(rolled with { Query = again.Query }),Json(again));
    }

    [Fact]
    public async Task History_is_read_only_and_fenced_like_the_report()
    {
        var railway = Railway(); using var host = Host(railway);
        var original = await Save(host); var snapshot = host.Snapshot();
        var history = host.AccountHistoryReport(Query(snapshot));
        Assert.Equal(railway.Construction.Accounts.LastSequence,history.JournalCursor);
        Assert.Equal(original,await Save(host));
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.AccountHistoryReport(Query(snapshot) with { ExpectedMinute = snapshot.Tick+1 })).Message);
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.AccountHistoryReport(Query(snapshot) with { ExpectedRevision = snapshot.Revision+1, Latest = true })).Message);
        Assert.Equal("staleEpoch",Assert.Throws<InvalidOperationException>(() => host.AccountHistoryReport(Query(snapshot) with { ExpectedWorldEpoch = snapshot.WorldEpoch+1 })).Message);
        Assert.Throws<ArgumentException>(() => host.AccountHistoryReport(Query(snapshot) with { ExpectedMinute = -1 }));
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        Assert.Equal("staleRevision",Assert.Throws<InvalidOperationException>(() => host.AccountHistoryReport(Query(snapshot))).Message);
        Assert.Equal(host.Snapshot().Tick,host.AccountHistoryReport(Query(snapshot,latest:true)).ObservedMinute);
    }
}
