using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

// ECON-D033: money stays within signed Int64. ExAV wrapped cash negative (unchecked
// long); the port refuses the booking atomically with a dedicated reason.
public class MoneyLimitTests
{
    static readonly GameTime Start = new(GameTime.StartMinute);

    [Fact]
    public void Earning_up_to_the_limit_succeeds_and_one_more_unit_is_refused_without_change()
    {
        var full = new ConstructionAccounts(long.MaxValue - 5).Earn(5, 1, Start, "fare");
        Assert.Equal(long.MaxValue, full.Cash);
        var error = Assert.Throws<MoneyLimitException>(() => full.Earn(1, 2, Start, "fare"));
        Assert.IsAssignableFrom<OverflowException>(error);   // existing overflow guards still reject
        Assert.Equal(long.MaxValue, full.Cash); Assert.Single(full.Transactions); Assert.Equal(0, full.TopUps);
        Assert.Throws<MoneyLimitException>(() => full.EarnMany([0, 1], 2, Start, "landSale", AccountGenre.Subsidiaries));
        Assert.Throws<MoneyLimitException>(() => full.EarnAndBook(1, ConstructionBooking.Spend(1), 2, Start, "trainMove"));
        Assert.Equal(full.Capture(), ConstructionAccounts.Restore(full.Capture()).Capture());
    }

    [Fact]
    public void Spending_beyond_cash_is_rescued_not_refused()
    {
        // Rescues keep cash representable, so even the largest charge books normally.
        var spent = new ConstructionAccounts().Book(ConstructionBooking.Spend(long.MaxValue), 1, Start, "quote");
        // ceil((2^63-1 - 15e9) / 1e10) rescues leave 8,145,224,193.
        Assert.Equal((8_145_224_193L, 922_337_203L), (spent.Cash, spent.TopUps));
    }

    // P8-03 follow-up: history folds lazily, so the refusal happens at the booking
    // that would overflow the genre total; reports of accepted states never throw.
    [Fact]
    public void Genre_history_totals_past_the_limit_are_refused_at_booking()
    {
        var full = new ConstructionAccounts().Book(ConstructionBooking.Spend(long.MaxValue), 1, Start, "quote");
        Assert.Throws<MoneyLimitException>(() => full.Book(ConstructionBooking.Spend(1), 2, Start, "quote"));
        // A later midnight folds today into the month: the year total still refuses.
        var tomorrow = new GameTime(GameTime.StartMinute + GameTime.Day);
        Assert.Throws<MoneyLimitException>(() => full.Book(ConstructionBooking.Spend(1), 2, tomorrow, "quote"));
        Assert.Equal(long.MaxValue, full.HistoryAt(new(GameTime.StartMinute + 2 * GameTime.Day))[AccountGenre.RailService].Expenditures.YearTotal);
        // Other genres keep their own totals.
        Assert.Equal(1, full.Book(ConstructionBooking.Spend(1, AccountGenre.Others), 2, tomorrow, "quote").HistoryAt(tomorrow)[AccountGenre.Others].Expenditures.Day);
    }

    static SessionHost TerrainHost()
    {
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Stock", new(32, 24, 8), 0);
        var w = new TerrainWorld(TerrainProfiles.Bundled, "Stock", new(32, 24, 8), 0,
            Enumerable.Repeat(new TerrainCell(1, TerrainSurface.Cut), 768), new(1, []), []);
        return new(new TerrainSessionState(w, TerrainProvenance.From(request)), "owner", TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve);
    }
    static async Task<WireMessage> Send(SessionHost h, CommandPayload p)
    { var t = h.Enqueue(new("owner"), new(Guid.NewGuid().ToString(), h.WorldEpoch, p)); h.Pump(0); return await t; }
    static async Task<byte[]> Save(SessionHost h) { var t = h.CaptureSave(); h.Pump(0); return await t; }

    [Fact]
    public async Task Train_sale_that_would_exceed_the_limit_is_rejected_with_money_limit_and_changes_nothing()
    {
        // Buy a train normally, then reopen the world with cash one unit below the limit.
        using var seed = TerrainHost(); var s = seed.Snapshot(); var b = RollingStockCatalog.Bundled.Trains[0].Binding;
        var buy = new FleetTradeQuery(s.WorldEpoch, s.Revision, s.Tick, s.ContentVersion, "buy", new(b.PackId, b.Version, b.CatalogHash, b.ContributionId), 3, 1, 0);
        Assert.IsType<AcceptedMessage>(await Send(seed, new TradeFleetCommand(buy, seed.PreviewFleetTrade(buy).Price)));
        var bought = SaveCodec.ReadWorld(await Save(seed), TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        var rich = new MixedSessionState(new(bought.World, new ConstructionAccounts(long.MaxValue - 1)), bought.Provenance,
            clock: bought.Clock.Capture(), random: bought.Random.Capture(), revision: bought.Revision);
        using var h = new SessionHost(rich, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve);
        var before = await Save(h); var read = h.Snapshot(); var train = read.Mixed!.Fleet!.Trains[0];
        var sale = new FleetTradeQuery(h.WorldEpoch, read.Revision, read.Tick, ProtocolIdentity.MixedContent, "sell", null, 0, 0, train.Id);
        // The quote itself refuses (the HTTP preview maps this to code moneyLimit) ...
        Assert.Throws<MoneyLimitException>(() => h.PreviewFleetTrade(sale));
        // ... and so does a command sent with any expected price, atomically.
        var rejected = Assert.IsType<RejectedMessage>(await Send(h, new TradeFleetCommand(sale, 1)));
        Assert.Equal("moneyLimit", rejected.Code);
        Assert.Equal(before, await Save(h)); Assert.Equal(long.MaxValue - 1, h.Snapshot().Cash);
    }
}
