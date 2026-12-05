using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-12 bank counter and bankbook windows (BankCounterForm, BankbookWindow): the
// deterministic world the Chromium journey uses. The rules and authority are P8-11
// (BankCounterTests); the panels read the existing `bank` quote and the published
// economy. This checks that the fixture is what the journey expects: an open counter
// one minute before a loan's 30-day warning and two minutes before closing time.
public class BankCounterWindowTests
{
    static readonly int[] MonthDays = [31,28,31,30,31,30,31,31,30,31,30,31];
    static long At(string s)
    {
        var year=int.Parse(s[1..s.IndexOf('-')],CultureInfo.InvariantCulture);var month=int.Parse(s.Substring(s.IndexOf('-')+1,2),CultureInfo.InvariantCulture);
        var day=int.Parse(s.Substring(s.IndexOf('-')+4,2),CultureInfo.InvariantCulture);
        var hour=int.Parse(s.Substring(s.IndexOf(' ')+1,2),CultureInfo.InvariantCulture);var minute=int.Parse(s.Substring(s.IndexOf(':')+1,2),CultureInfo.InvariantCulture);
        return (year-1)*GameTime.Year+(MonthDays.Take(month-1).Sum()+day-1)*GameTime.Day+hour*GameTime.Hour+minute;
    }
    static SessionHost Host(MixedSessionState s) => new(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task=h.Enqueue(p ?? new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static EconomyQuery Query(SnapshotMessage s) => new(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,"bank","1");

    // Thursday Y4-03-06 16:58, paused. Every instrument was opened at the counter in
    // its open hours, through production BankCounter; the clock then moved on with no
    // callback in between. Ids follow creation order:
    //   1 deposit, 3 years, 1,000,000 (Mon Y1-04-03 10:00): two whole years elapsed,
    //     so amountToday 1,005,000 and amountDue 1,022,500; renews at maturity.
    //   2 loan, 3 years, 2,000,000 (Wed Y1-04-05 16:59): its warning (due - 30 days)
    //     runs at Thu Y4-03-06 16:59, one Step from the fixture.
    //   3 deposit, 5 years, 500,000 (Wed Y1-04-05 16:59), marked to cancel at maturity.
    //   4 loan, 1 year, 1,000,000 (Mon Y4-03-03 10:00).
    // A second Step reaches 17:00: closed until Fri Y4-03-07 09:00.
    internal static MixedSessionState Fixture()
    {
        var world=EconomyStateTests.CityWorld();
        var construction=new MixedConstructionState(world);
        var clock=new ClockState(At("Y1-04-03 10:00"),0,[]);
        void Apply(BankOutcome o) { construction=o.Construction; clock=o.Clock; }
        Apply(BankCounter.Deposit(construction,clock,1_000_000,3));
        clock=clock with {AbsoluteMinute=At("Y1-04-05 16:59")};
        Apply(BankCounter.Borrow(construction,clock,2_000_000,3));
        Apply(BankCounter.Deposit(construction,clock,500_000,5));
        Apply(BankCounter.Cancel(construction,clock,[3],atMaturity:true));
        clock=clock with {AbsoluteMinute=At("Y4-03-03 10:00")};
        Apply(BankCounter.Borrow(construction,clock,1_000_000,1));
        clock=clock with {AbsoluteMinute=At("Y4-03-06 16:58")};
        var t=world.Terrain;
        var provenance=TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
        return new(construction,provenance,clock:clock,revision:construction.World.Revision);
    }

    static string Json(object value) => JsonSerializer.Serialize(value,WireJson.CreateOptions());

    [Fact]
    public async Task The_fixture_counter_warns_one_step_ahead_and_closes_on_the_next()
    {
        var state=Fixture();
        // No callback lies between any instrument's opening and the fixture minute.
        Assert.All(state.Clock.Capture().Pending,p=>Assert.True(p.DueMinute>At("Y4-03-06 16:58")));
        using var host=Host(state);
        var s=host.Snapshot();
        var quote=host.PreviewEconomy(Query(s));
        var bank=quote.Bank!;
        Assert.Null(quote.Reason);Assert.Equal("open",bank.Status);
        Assert.Equal((3_000_000L,1_500_000L,BankCounter.DebtLimitBase-3_000_000),(bank.TotalDebt,bank.TotalDeposit,bank.DebtLimit));
        Assert.Equal([(2L,2_000_000L,2_360_000L),(4,1_000_000,1_049_999)],bank.Loans.Select(l=>(l.Id,l.AmountToday,l.AmountDue)));
        Assert.Equal([(1L,1_005_000L,1_022_500L),(3,502_500,531_250)],bank.Deposits.Select(d=>(d.Id,d.AmountToday,d.AmountDue)));
        var published=s.Mixed!.Economy!.Bank;
        Assert.Equal([true,false],published.Deposits.Select(d=>d.RenewAtDue));
        Assert.All(published.Loans,l=>Assert.NotNull(l.WarningCallback));
        // Step 1 (16:59): loan 2's warning runs; the loan stays outstanding.
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        var warned=host.Snapshot().Mixed!.Economy!.Bank;
        Assert.Equal([null,"economy/bank/loan/4/warning"],warned.Loans.Select(l=>l.WarningCallback?.HandlerId));
        Assert.Equal(At("Y4-03-06 16:59"),host.Snapshot().Tick);
        // Step 2 (17:00): closed until Friday 09:00; transactions are refused.
        Assert.IsType<AcceptedMessage>(await Send(host,new StepCommand()));
        var closed=host.Snapshot();var counter=host.PreviewEconomy(Query(closed));
        Assert.Equal(("operationUnavailable","closed",At("Y4-03-07 09:00")),(counter.Reason,counter.Bank!.Status,counter.Bank.NextOpening));
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Send(host,new BorrowBankCommand(Query(closed),1,1))).Code);
    }

    [Fact]
    public void The_fixture_publishes_the_warning_notice_once()
    {
        var state=Fixture();
        state.AdvanceOneMinute();
        Assert.Equal(new[]{new EconomyNotice(EconomyNoticeKind.LoanWarning,2)},state.EconomyNotices);
        state.AdvanceOneMinute();
        Assert.Empty(state.EconomyNotices);
    }

    // The committed browser fixture is exactly this world, with the counter quote at
    // the fixture minute and after the two Steps (FREETRAIN_BANK_OUTPUT rewrites them).
    [Fact]
    public void Committed_browser_fixture_is_the_deterministic_bank_world()
    {
        var before=Fixture();
        using var host=Host(before.Freeze());
        var open=Json(host.PreviewEconomy(Query(host.Snapshot())).Bank!);
        var stepped=before.Freeze();stepped.AdvanceOneMinute();stepped.AdvanceOneMinute();
        using var closedHost=Host(stepped);
        var closed=Json(closedHost.PreviewEconomy(Query(closedHost.Snapshot())).Bank!);
        if (Environment.GetEnvironmentVariable("FREETRAIN_BANK_OUTPUT") is {} path)
        {
            File.WriteAllBytes(path,SaveCodec.Write(before));
            File.WriteAllText(path+".counter.json",open);
            File.WriteAllText(path+".closed.json",closed);
        }
        var fixture=Path.Combine(AppContext.BaseDirectory,"Economy/bank-v13.json");
        Assert.Equal(File.ReadAllBytes(fixture),SaveCodec.Write(before));
        Assert.Equal(File.ReadAllText(fixture+".counter.json"),open);
        Assert.Equal(File.ReadAllText(fixture+".closed.json"),closed);
        var reopened=SaveCodec.ReadWorld(SaveCodec.Write(before),TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(SaveCodec.Write(before),SaveCodec.Write(reopened));
    }
}
