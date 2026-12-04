// ExAV 883cf7d/trunk/core/world/subsidiaries/{SubsidiaryCompany,SubsidiaryMarket,Parameters}.cs.
// Original authors, LGPL-2.1-or-later.
// P8-09 subsidiary market domain: ownership, the source buy/sell transactions and
// the market list values. Listing and delisting run in the P7 repricing callback
// (SubsidiaryMarketSchedule); teardown on removal is EconomyGraph.Retaining.
using System.Collections.Immutable;

namespace FreeTrain.Online.Simulation;

public enum SubsidiaryTrade { Buy, Sell }

// One company as the market window shows it (MarketWindow.ListViewItemEx):
// name/location from the owner, 評価額 (market price), 収支 (profit), 売上 (sales)
// and 経費 (cost). Profit, cost and sales read the owner's current structure
// price with the land value of the last repricing, as the source getters do.
public sealed record SubsidiaryCompanyView(long StructureId, bool Half, bool Owned, bool Listed, long? ListedMinute,
    long MarketPrice, long Profit, long Cost, long Sales);

public static class SubsidiaryTrading
{
    // A completed P7 city owner carrying a subsidiary, or null. Sites have none.
    public static CityStructure? Company(MixedWorld world, long id) =>
        world.City?.TryStructure(id) is { Construction.IsEmpty: true, Subsidiary: not null } s ? s : null;

    // SubsidiaryCompany.isOwned. ECON-D008: fixed (Commercial) and variable owners
    // keep it in CityStructure.Owned, which is also their development protection.
    // HVStructure.isOwned is always true, so half owners keep protection and record
    // subsidiary ownership separately in OwnedHalves (initially not owned).
    public static bool IsOwned(MixedWorld world, CityStructure company) =>
        IsHalf(world, company) ? Economy(world).Subsidiaries.OwnedHalves.Contains(company.Id) : company.Owned;

    public static SubsidiaryCompanyView View(MixedWorld world, CityStructure company)
    {
        var subsidiary = company.Subsidiary ?? throw new ArgumentException("City structure has no subsidiary.");
        var structurePrice = world.City!.StructurePrice(company);
        var land = subsidiary.TotalLandValue;
        var listing = Economy(world).Subsidiaries.Listed.FirstOrDefault(l => l.StructureId == company.Id);
        return new(company.Id, IsHalf(world, company), IsOwned(world, company), listing != null, listing?.ListedMinute,
            subsidiary.MarketPrice, CityValuation.Profit(structurePrice, land), CityValuation.OperationCost(structurePrice, land),
            CityValuation.Sales(structurePrice, land));
    }

    // The SELL list (owned companies) and the BUY list (listed companies). The
    // source window inserts each addition at the top, so presentation orders both
    // newest first; the state keeps listing-minute then id order (ECON-D009).
    public static ImmutableArray<SubsidiaryCompanyView> Market(MixedWorld world, SubsidiaryTrade mode)
    {
        if (world.City is not { } city) return [];
        return mode == SubsidiaryTrade.Buy
            ? Economy(world).Subsidiaries.Listed.Reverse().Select(l => View(world, city.Structure(l.StructureId))).ToImmutableArray()
            : city.State.Structures.Where(s => s.Construction.IsEmpty && s.Subsidiary != null && IsOwned(world, s))
                .Select(s => View(world, s)).ToImmutableArray();
    }

    // Whether the source transaction's preconditions hold now: buy requires an
    // unowned listed company (Debug.Assert(!isOwned); Debug.Assert(onSale)), sell
    // an owned one (Debug.Assert(isOwned)). Release ExAV skips the assertions, but
    // the window only offers its own list, so a failed precondition is a rejection.
    public static bool CanTrade(MixedWorld world, CityStructure company, SubsidiaryTrade trade) => trade == SubsidiaryTrade.Buy
        ? !IsOwned(world, company) && Economy(world).Subsidiaries.Listed.Any(l => l.StructureId == company.Id)
        : IsOwned(world, company);

    // SubsidiaryCompany.buy / sell as one detached successor: the ownership change,
    // the BUY delisting and the Subsidiaries spend/earn of the current market price,
    // with its own bankruptcy rescues. A rejection leaves world and accounts intact.
    public static MixedConstructionState Trade(MixedConstructionState before, long id, SubsidiaryTrade trade, GameTime time)
    {
        var world = before.World;
        var company = Company(world, id) ?? throw new ArgumentException("Unknown subsidiary company.");
        if (!CanTrade(world, company, trade))
            throw new ArgumentException(trade == SubsidiaryTrade.Buy ? "Subsidiary is not on sale." : "Subsidiary is not owned.");
        var price = company.Subsidiary!.MarketPrice;
        var economy = Economy(world);
        var market = economy.Subsidiaries;
        string operation;
        ImmutableArray<AccountCall> calls;
        if (trade == SubsidiaryTrade.Buy)
        {
            // BUY.remove then SELL.add (SELL is derived from ownership).
            market = market with { Listed = market.Listed.RemoveAll(l => l.StructureId == id) };
            operation = EconomyOperations.SubsidiaryBuy; calls = EconomyReceipts.SubsidiaryBought(price);
        }
        else { operation = EconomyOperations.SubsidiarySell; calls = EconomyReceipts.SubsidiarySold(price); }
        var owned = trade == SubsidiaryTrade.Buy;
        if (IsHalf(world, company))
        {
            market = market with { OwnedHalves = owned ? market.OwnedHalves.Add(id).Sort() : market.OwnedHalves.Remove(id) };
            return before.ReplaceEconomy(world.Revision, new EconomyGraph(economy with { Subsidiaries = market }), calls, time, operation);
        }
        var graph = world.City!;
        var updated = company with { Revision = checked(company.Revision + 1), Owned = owned };
        var state = graph.State with { Structures = graph.State.Structures.Replace(company, updated) };
        var changed = CityConstruction.Replace(before, state, world.Spatial.NextEntityId, ConstructionBooking.None, time, operation,
            economy: new EconomyGraph(economy with { Subsidiaries = market }));
        return new(changed.World, before.Accounts.Post(calls, changed.World.Revision, time, operation));
    }

    private static bool IsHalf(MixedWorld world, CityStructure company) =>
        world.City!.Profile.Structure(company.Definition).Kind == CityStructureKind.Half;
    // A city world without economy state is the empty economy (P8-09).
    private static EconomyState Economy(MixedWorld world) => world.Economy?.State ?? EconomyState.Empty;
}
