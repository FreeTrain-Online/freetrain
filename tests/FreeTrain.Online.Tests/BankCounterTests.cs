using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// P8-11 bank domain: every P8-02 bank term, hour, setting and trace case through
// production code. Counter transactions are BankCounter; due, warning and renewal
// timers run in the detached economy minute (EconomyScheduler). The traces are the
// owner-decided record (ECON-D035/D036), which equals the P8-02 adapted literals
// except in the four ECON-Q001/Q002 cases.
public class BankCounterTests
{
    const long Day = GameTime.Day;
    static JsonDocument Fixtures() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-fixtures.json")));
    static JsonDocument Decisions() => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Spatial/economy-bank-decisions.json")));
    static IEnumerable<JsonElement> Cases(JsonDocument d, string group) => d.RootElement.GetProperty("groups").GetProperty(group).GetProperty("cases").EnumerateArray();

    static readonly int[] MonthDays = [31,28,31,30,31,30,31,31,30,31,30,31];
    static long At(string s)
    {
        var year=int.Parse(s[1..s.IndexOf('-')]);var month=int.Parse(s.Substring(s.IndexOf('-')+1,2));var day=int.Parse(s.Substring(s.IndexOf('-')+4,2));
        var hour=int.Parse(s.Substring(s.IndexOf(' ')+1,2));var minute=int.Parse(s.Substring(s.IndexOf(':')+1,2));
        return (year-1)*GameTime.Year+(MonthDays.Take(month-1).Sum()+day-1)*Day+hour*GameTime.Hour+minute;
    }
    static string Text(long minute)
    {
        var t=new GameTime(minute);
        return $"Y{t.YearNumber}-{t.Month:00}-{t.DayOfMonth:00} {t.HourOfDay:00}:{t.Minute:00}";
    }

    // ---- Terms, hours and settings ----
    [Fact]
    public void Every_term_case_gives_the_source_rates_interest_and_counter_labels()
    {
        using var doc=Fixtures();var count=0;
        foreach(var row in Cases(doc,"bankTerms"))
        {
            var i=row.GetProperty("input");var e=row.GetProperty("expected");
            var (p,term)=(i.GetProperty("principal").GetInt64(),i.GetProperty("termDays").GetInt64()*Day);
            var (loanRate,depositRate)=(BankTimers.LoanRate(term),BankTimers.DepositRate(term));
            Assert.Equal(e.GetProperty("debtRate").GetDouble(),loanRate);
            Assert.Equal(e.GetProperty("depositRate").GetDouble(),depositRate);
            Assert.Equal(e.GetProperty("debtInterestDue").GetInt64(),BankTimers.InterestDue(p,loanRate,term));
            Assert.Equal(e.GetProperty("depositInterestDue").GetInt64(),BankTimers.InterestDue(p,depositRate,term));
            var loan=new BankLoan(1,p,loanRate,0,term,0,false,null,null);
            var deposit=new BankDeposit(2,p,depositRate,BankTimers.DepositRate(GameTime.Year),0,term,true,false,null);
            Assert.Equal((e.GetProperty("debtAmountDue").GetInt64(),e.GetProperty("depositAmountDue").GetInt64()),(BankTimers.AmountDue(loan),BankTimers.AmountDue(deposit)));
            // tl_loan1/3/5 and tl_deposit1/3/5 show 100*rate.
            Assert.Equal((e.GetProperty("debtRatePercent").GetDouble(),e.GetProperty("depositRatePercent").GetDouble()),(100*loanRate,100*depositRate));
            count++;
        }
        Assert.Equal(25,count);
    }

    [Fact]
    public void Every_hour_case_gives_status_and_the_corrected_admission_and_next_opening()
    {
        using var doc=Fixtures();var count=0;
        foreach(var row in Cases(doc,"bankHours"))
        {
            var at=new GameTime(At(row.GetProperty("input").GetProperty("at").GetString()!));var e=row.GetProperty("expected");
            var status=BankCounter.Status(at) switch {BankStatus.Open=>"open",BankStatus.Closed=>"closed",_=>"holiday"};
            Assert.Equal((e.GetProperty("dow").GetInt32(),e.GetProperty("status").GetString()),(at.DayOfWeek,status));
            var adapted=e.GetProperty("adapted");
            // ECON-D014: admitted exactly when the status is OPEN (never 17:xx).
            Assert.Equal(adapted.GetProperty("admitted").GetBoolean(),BankCounter.Status(at)==BankStatus.Open);
            Assert.Equal(adapted.GetProperty("nextOpening").GetString(),Text(BankCounter.NextOpening(at)));
            count++;
        }
        Assert.Equal(20,count);
    }

    [Fact]
    public void Bundled_settings_open_nine_to_seventeen_with_every_operation()
    {
        using var doc=Fixtures();
        var e=Cases(doc,"bankSettings").Single(c=>c.GetProperty("id").GetString()=="settings-bundled").GetProperty("expected");
        Assert.Equal((e.GetProperty("openHour").GetInt32(),e.GetProperty("closeHour").GetInt32()),(BankCounter.OpenHour,BankCounter.CloseHour));
        Assert.Equal((e.GetProperty("canBorrow").GetBoolean(),e.GetProperty("canRepay").GetBoolean(),e.GetProperty("canDeposit").GetBoolean(),e.GetProperty("canCancel").GetBoolean()),
            (BankCounter.CanBorrow,BankCounter.CanRepay,BankCounter.CanDeposit,BankCounter.CanCancel));
        Assert.Equal([1,3,5],BankCounter.TermYears.ToArray());
    }

    // ---- Traces through production ----
    static MixedConstructionState World(long cash) =>
        new(EconomyStateTests.CityWorld(),new ConstructionAccounts(cash));
    static EconomyCandidate Start(long cash)
    {
        var state=World(cash);
        // A world gains economy state with its first bank transaction; the detached
        // minute needs a graph, so the traces start from the empty economy.
        return new(state.ReplaceEconomy(state.World.Revision,new(EconomyState.Empty),[],new(GameTime.StartMinute),"economy"),
            new(GameTime.StartMinute,0,[]),new RandomStreams(7).Capture());
    }
    static EconomyCandidate AtMinute(EconomyCandidate c, long minute) => new(c.Construction,c.Clock with {AbsoluteMinute=minute},c.Random);
    static BankState Bank(EconomyCandidate c) => c.Construction.World.Economy!.State.Bank;
    sealed record Step(string At, string Event, EconomyCandidate Before, EconomyCandidate After, Dictionary<string,object> Fields);

    // Replays a trace: counter clicks clamp as the source form does (review), then
    // the authoritative transaction runs; timers run minute by minute in between.
    static List<Step> Replay(JsonElement input)
    {
        var c=Start(input.GetProperty("cash").GetInt64());
        var steps=new List<Step>();var made=new List<long?>();
        var until=At(input.GetProperty("until").GetString()!);
        var ops=input.GetProperty("operations").EnumerateArray().Select((o,n)=>(At:At(o.GetProperty("at").GetString()!),N:n,Op:o))
            .OrderBy(x=>x.At).ThenBy(x=>x.N).ToArray();
        void Timers(long through)
        {
            while(c.Clock.Pending.Length>0 && c.Clock.Pending.Min(a=>a.DueMinute)<=through)
            {
                var due=c.Clock.Pending.Min(a=>a.DueMinute);var before=AtMinute(c,due-1);
                var actions=before.Clock.Pending.Where(a=>a.DueMinute==due).ToArray();
                Assert.Single(actions);
                var after=EconomyScheduler.AdvanceOneMinute(before);
                var key=EconomyHandlers.Parse(actions[0].HandlerId);
                var index=made.IndexOf(key.Id);
                var fields=new Dictionary<string,object>();
                string name;
                switch(key.Kind)
                {
                    case EconomyHandlerKind.LoanWarning:
                        name="loanWarning";fields["loan"]=index;fields["orphan"]=false;
                        fields["warned"]=EconomyScheduler.Notices(before.Construction.World.Economy,after.Construction.World.Economy).Contains(new(EconomyNoticeKind.LoanWarning,key.Id));
                        break;
                    case EconomyHandlerKind.LoanDue: name="loanDue";fields["loan"]=index;fields["orphan"]=false;break;
                    case EconomyHandlerKind.DepositDue:
                        fields["deposit"]=index;fields["orphan"]=false;
                        if(Bank(after).Deposits.SingleOrDefault(d=>d.Id==key.Id) is {} renewed)
                        { name="depositRenewed";fields["corpus"]=renewed.Principal;fields["due"]=Text(renewed.DueMinute); }
                        else name="depositMatured";
                        break;
                    default: throw new InvalidOperationException(key.Kind.ToString());
                }
                steps.Add(new(Text(due),name,before,after,fields));c=after;
            }
        }
        foreach(var (at,_,op) in ops)
        {
            Timers(at);
            var before=AtMinute(c,at);var bank=Bank(before);var now=new GameTime(at);var cash=before.Construction.Accounts.Cash;
            var kind=op.GetProperty("op").GetString()!;
            var fields=new Dictionary<string,object>();
            BankOutcome? outcome=null;
            switch(kind)
            {
                case "borrow":
                {
                    var limit=BankCounter.DebtLimit(bank);
                    var want=op.GetProperty("amount").ValueKind==JsonValueKind.String ? limit : op.GetProperty("amount").GetInt64(); // MAX fills the limit
                    var (v,clamped)=BankCounter.Clamp(want,limit);
                    if(v>0) outcome=BankCounter.Borrow(before.Construction,before.Clock,v,op.GetProperty("years").GetInt32());
                    made.Add(v>0 ? bank.NextAssetId : null);fields["principal"]=Math.Max(v,0);fields["clamped"]=clamped;
                    break;
                }
                case "deposit":
                {
                    var want=op.TryGetProperty("amount",out var a) ? a.GetInt64() : BankCounter.DepositFill(cash,op.GetProperty("percent").GetInt32());
                    var (v,clamped)=BankCounter.Clamp(want,cash);
                    if(v>0) outcome=BankCounter.Deposit(before.Construction,before.Clock,v,op.GetProperty("years").GetInt32());
                    made.Add(v>0 ? bank.NextAssetId : null);fields["principal"]=v;fields["clamped"]=clamped;
                    break;
                }
                case "repay":
                {
                    var loans=op.GetProperty("loans").EnumerateArray().Select(k=>made[k.GetInt32()]!.Value).ToArray();
                    var (v,clamped)=BankCounter.Clamp(op.GetProperty("amount").GetInt64(),BankCounter.MaximumRepayment(bank,loans,now));
                    outcome=BankCounter.Repay(before.Construction,before.Clock,loans,v);fields["clamped"]=clamped;
                    break;
                }
                case "cancelNow" or "cancelAtDue":
                {
                    var deposits=op.GetProperty("deposits").EnumerateArray().Select(k=>made[k.GetInt32()]!.Value).ToArray();
                    outcome=BankCounter.Cancel(before.Construction,before.Clock,deposits,kind=="cancelAtDue");
                    break;
                }
                default: throw new InvalidOperationException(kind);
            }
            var after=outcome==null ? before : new EconomyCandidate(outcome.Construction,outcome.Clock,before.Random);
            steps.Add(new(Text(at),kind,before,after,fields));c=after;
        }
        Timers(until);
        return steps;
    }

    public static TheoryData<string> TraceCases => new() {"bank-loan-full-cycle","bank-loan-partial-then-full","bank-two-loans-remainder",
        "bank-loan-limit-clamp","bank-deposit-renewal","bank-deposit-cancel-at-due","bank-deposit-early-cancel-years",
        "bank-quick-deposit-and-recalc","bank-deposit-orphan-renewal","bank-deposit-double-payout","bank-loan-max-fill"};

    [Theory]
    [MemberData(nameof(TraceCases))]
    public void Bank_trace_reproduces_the_owner_decided_record_in_production(string id)
    {
        using var fixtures=Fixtures();using var decisions=Decisions();
        var input=Cases(fixtures,"bankTraces").Single(c=>c.GetProperty("id").GetString()==id).GetProperty("input");
        var expected=decisions.RootElement.GetProperty("traces").EnumerateArray().Single(t=>t.GetProperty("id").GetString()==id)
            .GetProperty("decided").EnumerateArray().ToArray();
        var steps=Replay(input);
        Assert.Equal(expected.Select(e=>(e.GetProperty("at").GetString()!,e.GetProperty("event").GetString()!)),steps.Select(s=>(s.At,s.Event)));
        foreach(var (e,s) in expected.Zip(steps))
        {
            var bank=Bank(s.After);
            var journal=s.After.Construction.Accounts.Transactions.Skip(s.Before.Construction.Accounts.Transactions.Length).ToArray();
            Assert.Equal(e.GetProperty("bookings").EnumerateArray().Select(b=>(b[0].GetString()!,b[1].GetInt64())),
                journal.Select(t=>(t.Expenditure>0 ? "spend" : "earn",Math.Max(t.Expenditure,t.Revenue))));
            Assert.All(journal,t=>Assert.Equal(AccountGenre.Others,t.Genre));
            // One transaction or callback is one world revision (ECON-D017).
            Assert.Single(journal.Select(t=>t.WorldRevision).Distinct().DefaultIfEmpty());
            Assert.Equal((e.GetProperty("cash").GetInt64(),e.GetProperty("totalDebt").GetInt64(),e.GetProperty("totalDeposit").GetInt64(),e.GetProperty("limit").GetInt64()),
                (s.After.Construction.Accounts.Cash,bank.TotalDebt,bank.TotalDeposit,BankCounter.DebtLimit(bank)));
            // ECON-D005: the summary and counter liabilities read the bank total.
            Assert.Equal(e.GetProperty("summaryLiabilities").GetInt64(),bank.TotalDebt);
            foreach(var (k,v) in s.Fields)
                Assert.Equal(e.GetProperty(k).ValueKind switch {JsonValueKind.True or JsonValueKind.False=>(object)e.GetProperty(k).GetBoolean(),
                    JsonValueKind.String=>e.GetProperty(k).GetString()!,_=>e.GetProperty(k).GetInt64()},v is int n ? (long)n : v);
            Assert.Equal(e.EnumerateObject().Select(p=>p.Name).Except(["at","event","bookings","cash","totalDebt","totalDeposit","limit","summaryLiabilities"]).Order(),
                s.Fields.Keys.Order());
            // ECON-D036: no closed instrument is retained, and every retained one
            // owns exactly its pending callbacks.
            Assert.All(bank.Loans,l=>Assert.False(l.Closed));Assert.All(bank.Deposits,d=>Assert.False(d.Closed));
            Assert.Equal(s.After.Construction.World.Economy!.Callbacks.Select(a=>a.Registration).Order(),
                s.After.Clock.Pending.Where(a=>EconomyHandlers.IsEconomy(a.HandlerId)).Select(a=>a.Registration).Order());
        }
    }

    [Fact]
    public void Decided_traces_differ_from_the_P8_02_literals_only_where_the_owner_questions_apply()
    {
        using var fixtures=Fixtures();using var decisions=Decisions();
        foreach(var t in decisions.RootElement.GetProperty("traces").EnumerateArray())
        {
            var row=Cases(fixtures,"bankTraces").Single(c=>c.GetProperty("id").GetString()==t.GetProperty("id").GetString());
            var same=JsonElement.DeepEquals(row.GetProperty("expected").GetProperty("adapted"),t.GetProperty("decided"));
            Assert.Equal(t.GetProperty("ownerQuestions").GetArrayLength()==0,same);
        }
        // ECON-D035: a full repayment leaves the totals of the recalculation (0), not -619,462.
        var full=decisions.RootElement.GetProperty("traces").EnumerateArray().Single(t=>t.GetProperty("id").GetString()=="bank-loan-partial-then-full")
            .GetProperty("decided").EnumerateArray().ToArray();
        Assert.Equal(0,full[2].GetProperty("totalDebt").GetInt64());
        // ECON-D036: no orphan due charges the repaid loan again.
        Assert.DoesNotContain(full,e=>e.GetProperty("event").GetString()=="loanDue");
    }

    // ---- Scenarios ----
    [Fact]
    public void Scenario_027_deposit_and_loan_cash_deltas_and_028_corrected_totals()
    {
        // SCN-027: 100,000 for 364/365/730 days.
        Assert.Equal([0.0,0.0025,0.005],new[]{364L,365,730}.Select(d=>BankTimers.DepositRate(d*Day)));
        Assert.Equal([0L,250,1000],new[]{364L,365,730}.Select(d=>BankTimers.InterestDue(100_000,BankTimers.DepositRate(d*Day),d*Day)));
        Assert.Equal([0L,5000,11000],new[]{364L,365,730}.Select(d=>BankTimers.InterestDue(100_000,BankTimers.LoanRate(d*Day),d*Day)));
        using var doc=Fixtures();
        var cancel=Replay(Cases(doc,"bankTraces").Single(c=>c.GetProperty("id").GetString()=="bank-deposit-cancel-at-due").GetProperty("input"));
        Assert.Equal(-100_000,cancel[0].After.Construction.Accounts.Cash-cancel[0].Before.Construction.Accounts.Cash);
        Assert.Equal(100_250,cancel[^1].After.Construction.Accounts.Cash-cancel[^1].Before.Construction.Accounts.Cash);
        // Debt principal is earned at opening, principal + interest spent at due.
        var loan=Replay(Cases(doc,"bankTraces").Single(c=>c.GetProperty("id").GetString()=="bank-loan-full-cycle").GetProperty("input"));
        Assert.Equal(1_000_000,loan[0].After.Construction.Accounts.Cash-loan[0].Before.Construction.Accounts.Cash);
        Assert.Equal(-1_049_999,loan[^1].After.Construction.Accounts.Cash-loan[^1].Before.Construction.Accounts.Cash);
        // SCN-028 (EXAV-SCN-D02): ExAV's recalculation sums the debt list for both
        // totals (105,000 / 105,000); ECON-D011 sums deposits (105,000 / 100,250).
        var open=Start(15_000_000_000).Construction;var clock=new ClockState(At("Y1-04-03 10:00"),0,[]);
        var o=BankCounter.Borrow(open,clock,100_000,1);
        o=BankCounter.Deposit(o.Construction,o.Clock,100_000,1);
        o=BankCounter.Deposit(o.Construction,o.Clock,1,1);
        o=BankCounter.Cancel(o.Construction,o.Clock,[3],false); // a deposit cancellation recalculates
        Assert.Equal((105_000L,100_250L),(Bank(o).TotalDebt,Bank(o).TotalDeposit));
    }

    // ---- Weekend maturity and renewal across years (ECON-D014: timers ignore hours) ----
    [Fact]
    public void Instruments_mature_and_renew_on_a_weekend_while_the_counter_is_closed()
    {
        var c=Start(15_000_000_000);
        var friday=At("Y1-04-07 10:00");Assert.Equal(5,new GameTime(friday).DayOfWeek);
        var o=BankCounter.Borrow(c.Construction,c.Clock with {AbsoluteMinute=friday},1_000_000,1);
        o=BankCounter.Deposit(o.Construction,o.Clock,100_000,1);
        o=BankCounter.Deposit(o.Construction,o.Clock,200_000,3);
        o=BankCounter.Cancel(o.Construction,o.Clock,[2],atMaturity:true);
        c=new(o.Construction,o.Clock,c.Random);
        var saturday=At("Y2-04-07 10:00");
        Assert.Equal((6,BankStatus.Holiday),(new GameTime(saturday).DayOfWeek,BankCounter.Status(new(saturday))));
        while(c.Clock.Pending.Min(a=>a.DueMinute)<saturday) c=EconomyScheduler.AdvanceOneMinute(AtMinute(c,c.Clock.Pending.Min(a=>a.DueMinute)-1));
        var before=AtMinute(c,saturday-1);var after=EconomyScheduler.AdvanceOneMinute(before);
        // The loan (id 1, due) and the marked one-year deposit (id 2, matured) close
        // in the same minute in FIFO order: spend 1,049,999, then earn 100,250.
        var journal=after.Construction.Accounts.Transactions.Skip(before.Construction.Accounts.Transactions.Length).ToArray();
        Assert.Equal([(1_049_999L,0L),(0L,100_250L)],journal.Select(t=>(t.Expenditure,t.Revenue)));
        Assert.Equal([EconomyOperations.BankLoanDue,EconomyOperations.BankDepositDue],journal.Select(t=>t.Operation));
        var bank=Bank(after);
        Assert.Empty(bank.Loans);
        Assert.Equal(3,bank.Deposits.Single().Id);
        // The three-year deposit renews three 365-day years later, compounding
        // without a booking, across fiscal (April) and calendar years.
        var renewal=bank.Deposits.Single().DueMinute;
        Assert.Equal("Y4-04-07 10:00",Text(renewal));
        while(after.Clock.Pending.Min(a=>a.DueMinute)<renewal) after=EconomyScheduler.AdvanceOneMinute(AtMinute(after,after.Clock.Pending.Min(a=>a.DueMinute)-1));
        var renewed=EconomyScheduler.AdvanceOneMinute(AtMinute(after,renewal-1));
        Assert.Equal(after.Construction.Accounts.Transactions.Length,renewed.Construction.Accounts.Transactions.Length);
        var d=Bank(renewed).Deposits.Single();
        Assert.Equal((204_500L,"Y7-04-07 10:00"),(d.Principal,Text(d.DueMinute)));
        // The counter refuses every transaction on the weekend.
        var refused=Assert.Throws<BankRefusedException>(()=>BankCounter.Borrow(after.Construction,after.Clock with {AbsoluteMinute=saturday},1,1));
        Assert.Equal(BankRefusal.Closed,refused.Reason);
    }

    // ---- Refusals are atomic ----
    [Fact]
    public void Counter_refuses_closed_hours_limits_funds_overpayment_and_stale_instruments()
    {
        var c=Start(1_000_000);var open=c.Clock with {AbsoluteMinute=At("Y1-04-03 10:00")};
        BankRefusal Refused(Func<BankOutcome> run) => Assert.Throws<BankRefusedException>(run).Reason;
        // ECON-D014: 08:59 and 17:00 (ExAV admits 17:xx) are closed; the weekend is a holiday.
        foreach(var t in new[]{"Y1-04-03 08:59","Y1-04-03 17:00","Y1-04-03 17:59","Y1-04-08 12:00"})
            Assert.Equal(BankRefusal.Closed,Refused(()=>BankCounter.Borrow(c.Construction,c.Clock with {AbsoluteMinute=At(t)},1,1)));
        Assert.Equal(BankRefusal.Limit,Refused(()=>BankCounter.Borrow(c.Construction,open,BankCounter.DebtLimitBase+1,1)));
        Assert.Equal(BankRefusal.Funds,Refused(()=>BankCounter.Deposit(c.Construction,open,1_000_001,1)));
        Assert.Throws<ArgumentException>(()=>BankCounter.Borrow(c.Construction,open,1,2));
        Assert.Throws<ArgumentException>(()=>BankCounter.Deposit(c.Construction,open,0,1));
        var o=BankCounter.Borrow(c.Construction,open,1_000_000,5);
        o=BankCounter.Deposit(o.Construction,o.Clock,500_000,1);
        Assert.Equal(BankRefusal.Repayment,Refused(()=>BankCounter.Repay(o.Construction,o.Clock,[1],1_000_001)));
        Assert.Equal(BankRefusal.Instrument,Refused(()=>BankCounter.Repay(o.Construction,o.Clock,[2],1)));
        Assert.Equal(BankRefusal.Instrument,Refused(()=>BankCounter.Cancel(o.Construction,o.Clock,[1],false)));
        Assert.Throws<ArgumentException>(()=>BankCounter.Repay(o.Construction,o.Clock,[1,1],1));
        Assert.Throws<ArgumentException>(()=>BankCounter.Cancel(o.Construction,o.Clock,[],false));
        var marked=BankCounter.Cancel(o.Construction,o.Clock,[2],true);
        Assert.Equal(BankRefusal.Unchanged,Refused(()=>BankCounter.Cancel(marked.Construction,marked.Clock,[2],true)));
        // ECON-F003: a late partial repayment that would leave no principal is refused;
        // the full amountToday is still admitted.
        var l=BankCounter.Borrow(c.Construction,open,1_000_000,5);
        var late=l.Clock with {AbsoluteMinute=At("Y5-04-02 10:00")};
        var first=BankCounter.Repay(l.Construction,late,[1],700_000);
        var loan=Bank(first).Loans.Single();
        var today=BankCounter.AmountToday(loan,new(late.AbsoluteMinute));
        Assert.Equal(today,loan.Principal+loan.FixedInterest);
        Assert.Equal(BankRefusal.Repayment,Refused(()=>BankCounter.Repay(first.Construction,first.Clock,[1],today-1)));
        var closed=BankCounter.Repay(first.Construction,first.Clock,[1],today);
        Assert.Empty(Bank(closed).Loans);
        Assert.DoesNotContain(closed.Clock.Pending,a=>a.HandlerId.StartsWith("economy/bank/loan/",StringComparison.Ordinal));
    }

    static BankState Bank(BankOutcome o) => o.Construction.World.Economy!.State.Bank;

    // ---- Session authority ----
    static SessionHost Host(MixedSessionState state) => new(state,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
    static async Task<byte[]> Save(SessionHost h) { var task=h.CaptureSave(); h.Pump(0); return await task; }
    static MixedSessionState Read(byte[] bytes) => SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
    static async Task<WireMessage> Send(SessionHost h, CommandPayload payload, ParticipantContext? p = null)
    { var task=h.Enqueue(p ?? new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,payload)); h.Pump(0); return await task; }
    static EconomyQuery Query(SnapshotMessage s, string subject = "bank", string id = "1") => new(s.WorldEpoch,s.Revision,s.Tick,s.ContentVersion,subject,id);
    static string Code(WireMessage m) => Assert.IsType<RejectedMessage>(m).Code;
    static MixedSessionState Session(long minute)
    {
        var world=EconomyStateTests.CityWorld();var construction=new MixedConstructionState(world);var t=world.Terrain;
        var provenance=TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
        return new(construction,provenance,clock:new(minute,0,[]),revision:construction.World.Revision);
    }

    [Fact]
    public async Task Bank_commands_materialize_the_economy_revalidate_quotes_and_reopen_exactly()
    {
        using var host=Host(Session(At("Y1-04-03 10:00")));
        var op=new ParticipantContext("operator",ParticipantRole.Operator);var observer=new ParticipantContext("viewer",ParticipantRole.Observer);
        host.RegisterParticipant(op);host.RegisterParticipant(observer);
        var s=host.Snapshot();Assert.Null(s.Mixed!.Economy);var original=await Save(host);
        // The counter quote in a world without economy state: no booking or mutation.
        var quote=host.PreviewEconomy(Query(s));
        Assert.Null(quote.Reason);Assert.Equal(BankCounter.DebtLimitBase,quote.Amount);
        Assert.Equal(("open",s.Tick,0L,0L),(quote.Bank!.Status,quote.Bank.NextOpening,quote.Bank.TotalDebt,quote.Bank.TotalDeposit));
        Assert.Equal([(1,0.049999999999999996,0.0025),(3,0.06,0.0075),(5,0.07,0.0125)],quote.Bank.Terms.Select(t=>(t.Years,t.LoanRate,t.DepositRate)));
        Assert.Throws<ArgumentException>(()=>host.PreviewEconomy(Query(s,id:"2")));
        Assert.Equal(original,await Save(host));
        // Observers are read-only; bad shapes are invalid; refusals change nothing.
        var q=Query(s);
        Assert.Equal("notAuthorized",Code(await Send(host,new BorrowBankCommand(q,1,1_000_000),observer)));
        Assert.Equal("invalidInput",Code(await Send(host,new BorrowBankCommand(q,2,1_000_000),op)));
        Assert.Equal("invalidInput",Code(await Send(host,new BorrowBankCommand(q with {Subject="loan"},1,1_000_000),op)));
        Assert.Equal("operationUnavailable",Code(await Send(host,new BorrowBankCommand(q,1,BankCounter.DebtLimitBase+1),op)));
        Assert.Equal("operationUnavailable",Code(await Send(host,new DepositBankCommand(q,1,s.Cash+1),op)));
        Assert.Equal("staleRevision",Code(await Send(host,new RepayBankCommand(q,[1],1),op)));
        Assert.Equal(original,await Save(host));
        // Two Operators review the same quote; the second borrow finds the limit changed.
        var first=host.Enqueue(op,new("borrow-1",1,new BorrowBankCommand(q,1,1_000_000)));
        var second=host.Enqueue(new("owner"),new("borrow-2",1,new BorrowBankCommand(q,3,2_000_000)));host.Pump(0);
        Assert.IsType<AcceptedMessage>(await first);Assert.Equal("staleRevision",Code(await second));
        var a=host.Snapshot();
        Assert.Equal(s.Cash+1_000_000,a.Cash);
        var receipt=a.Mixed!.Accounts.Transactions[^1];
        Assert.Equal((EconomyOperations.BankBorrow,AccountGenre.Others.SourceId(),1_000_000L),(receipt.Operation,receipt.Genre,receipt.Revenue));
        Assert.Equal(["economy/bank/loan/1/due","economy/bank/loan/1/warning"],a.Mixed.Queue!.Pending.Where(x=>x.HandlerId.StartsWith("economy/",StringComparison.Ordinal)).Select(x=>x.HandlerId).Order());
        // A fresh quote borrows again and deposits; the totals follow the source increments.
        var b=Query(a);host.PreviewEconomy(b);
        Assert.IsType<AcceptedMessage>(await Send(host,new BorrowBankCommand(b,3,2_000_000),op));
        var c=Query(host.Snapshot());host.PreviewEconomy(c);
        Assert.IsType<AcceptedMessage>(await Send(host,new DepositBankCommand(c,1,500_000),op));
        var counter=host.PreviewEconomy(Query(host.Snapshot())).Bank!;
        Assert.Equal((3_000_000L,500_000L,BankCounter.DebtLimitBase-3_000_000),(counter.TotalDebt,counter.TotalDeposit,counter.DebtLimit));
        Assert.Equal([(1L,1_000_000L,1_049_999L),(2,2_000_000,2_360_000)],counter.Loans.Select(l=>(l.Id,l.AmountToday,l.AmountDue)));
        Assert.Equal([(3L,500_000L,501_250L)],counter.Deposits.Select(d=>(d.Id,d.AmountToday,d.AmountDue)));
        // Cancellation revalidates its payout; repaying loan 1 in full drops it and its callbacks (ECON-D035/D036).
        var d=Query(host.Snapshot());host.PreviewEconomy(d);
        Assert.Equal("staleRevision",Code(await Send(host,new CancelDepositCommand(d,[3],"now",499_999),op)));
        Assert.Equal("invalidInput",Code(await Send(host,new CancelDepositCommand(d,[3],"later",0),op)));
        Assert.IsType<AcceptedMessage>(await Send(host,new CancelDepositCommand(d,[3],"atMaturity",0),op));
        var e=Query(host.Snapshot());host.PreviewEconomy(e);
        Assert.IsType<AcceptedMessage>(await Send(host,new RepayBankCommand(e,[1,2],1_500_000),op));
        var f=host.Snapshot();
        Assert.Equal([1_000_000L,500_000L],f.Mixed!.Accounts.Transactions.TakeLast(2).Select(t=>t.Expenditure));
        Assert.Equal(f.Mixed.Accounts.Transactions[^1].WorldRevision,f.Mixed.Accounts.Transactions[^2].WorldRevision);
        Assert.Equal([2L],f.Mixed.Economy!.Bank.Loans.Select(l=>l.Id));
        Assert.DoesNotContain(f.Mixed.Queue!.Pending,x=>x.HandlerId.StartsWith("economy/bank/loan/1/",StringComparison.Ordinal));
        Assert.False(f.Mixed.Economy.Bank.Deposits.Single().RenewAtDue);
        // Recalculated at the closing repayment, then decremented by the partial one.
        Assert.Equal(2_360_000-500_000L,f.Mixed.Economy.Bank.TotalDebt);
        // Exact reopen of the bank and its queue.
        var saved=await Save(host);var reopened=Read(saved);
        Assert.Equal(saved,SaveCodec.Write(reopened));
        Assert.Equal(f.Mixed.Economy.Bank.TotalDebt,reopened.World.Economy!.State.Bank.TotalDebt);
    }

    [Fact]
    public async Task A_closed_counter_quotes_its_next_opening_and_refuses_every_transaction()
    {
        using var host=Host(Session(At("Y1-04-07 17:30")));
        var s=host.Snapshot();var quote=host.PreviewEconomy(Query(s));
        // ECON-D014: Friday 17:30 is closed (ExAV would still open the window); next is Monday 09:00.
        Assert.Equal(("operationUnavailable","closed","Y1-04-10 09:00"),(quote.Reason,quote.Bank!.Status,Text(quote.Bank.NextOpening)));
        Assert.Equal("operationUnavailable",Code(await Send(host,new BorrowBankCommand(Query(s),1,1))));
        Assert.Equal("operationUnavailable",Code(await Send(host,new DepositBankCommand(Query(s),1,1))));
        Assert.Null(host.Snapshot().Mixed!.Economy);
    }
}
