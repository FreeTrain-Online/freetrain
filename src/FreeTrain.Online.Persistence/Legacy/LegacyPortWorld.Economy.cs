using System.Collections.Immutable;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence.Legacy;

public static partial class LegacyPortWorldBuilder
{
    private sealed partial class Builder
    {
        private const string EconomyType = "freetrain.finance.stock.Economy";
        // OpponentTeam.OPPONENTS, in source order. Two teams share the same
        // strength and popularity, so the serialized name disambiguates them.
        private static readonly string[] StadiumOpponentNames =
        [
            "ペカルタ泉台", "モソデティオ山岳", "古都ミサンガ", "湘北ベルマーレ", "ナイビレックス新形", "小宮アルジャジーラ",
            "ガンバレ太阪", "ヴィッセル榊戸", "横濱Fマノリス", "サソルッチェ狭島", "ジュピロ磐口", "ツヨイゾ太阪",
            "州崎アカンターレ", "鹿鳥アントラーズ", "名護屋クランハス", "FC束京", "浦和ブルース", "清氷エスプリズ",
        ];

        // World.otherObjects' economy roots (P8 handoff, "P10 desktop economy import"): the subsidiary
        // market, BankModule and the stock market (Economy) become the port's EconomyGraph.
        private EconomyGraph? Economy(CityPart city)
        {
            var listed = ImmutableArray.CreateBuilder<SubsidiaryListing>();
            var ownedHalves = ImmutableArray.CreateBuilder<long>();
            if (city.Graph is { } graph)
            {
                var halves = graph.State.Structures.Where(s => !s.Halves.IsEmpty).Select(s => s.Id).ToHashSet();
                var companies = w.Subsidiaries.ToDictionary(s => s.SourceId);
                // SubsidiaryMarket BUY lists companies for sale; the port lists them by listing minute, which
                // ExAV does not keep (its BUY is a hash set): every listing takes the import minute.
                var buy = w.SubsidiaryMarkets.Where(m => m.Key.EndsWith("buy", StringComparison.OrdinalIgnoreCase)).SelectMany(m => m.OnSaleIds).ToHashSet();
                foreach (var s in graph.State.Structures.Where(s => s.Subsidiary is not null))
                {
                    var legacy = w.Structures.First(x => Identities.TryGetValue(x.SourceId, out var id) && id == s.Id);
                    var company = companies[legacy.SubsidiaryId!.Value];
                    if (halves.Contains(s.Id) && company.IsOwned) ownedHalves.Add(s.Id);
                    var owned = halves.Contains(s.Id) ? company.IsOwned : s.Owned;
                    if (!owned && buy.Contains(company.SourceId)) listed.Add(new(s.Id, now));
                }
            }
            var bank = Bank();
            var stocks = Stocks();
            var stadiums = Stadiums(city);
            if (w.Bank is null && stocks is null && listed.Count == 0 && ownedHalves.Count == 0 && stadiums.IsEmpty) return null;
            return new(new(new(listed.ToImmutable(), ownedHalves.ToImmutable()), bank, stocks, stadiums));
        }

        // BankModule: DebtEx loans and FixedDeposit deposits. Both FloatingAsset constructors the counter
        // uses give unit period = term, so Start/Due and the rate are the instrument. The totals are
        // recomputed from the instruments (CASCADE-F04, ECON-D011) and a difference is noted.
        private BankState Bank()
        {
            if (w.Bank is not { } b) return BankState.Empty;
            long next = 1;
            var loans = ImmutableArray.CreateBuilder<BankLoan>();
            var deposits = ImmutableArray.CreateBuilder<BankDeposit>();
            foreach (var l in b.Loans)
            {
                if (l.Canceled) { Note(LegacyPortNoteKind.UnrepresentedState, l.SourceId, null, "a cancelled loan is not retained (ECON-D036)"); continue; }
                var id = next++;
                var start = l.Beginning?.Minutes ?? now;
                var due = l.Due?.Minutes ?? throw new ArgumentException($"loan {l.SourceId} has no due time");
                var dueCallback = AssetDue(l.SourceId, EconomyHandlers.LoanDue(id), due);
                // ECON-D016: the source's warning flag starts cancelled; the port warns 30 days before due.
                ScheduledAction? warning = due - BankTimers.WarningLead > now
                    ? Register(EconomyHandlers.LoanWarning(id), due - BankTimers.WarningLead, 0, l.SourceId, "the loan's due warning (ECON-D016)") : null;
                loans.Add(new(id, l.Corpus, l.Interest, start, due, l.InterestFixed ?? 0, false, dueCallback, warning));
            }
            foreach (var d in b.Deposits)
            {
                if (d.Canceled) { Note(LegacyPortNoteKind.UnrepresentedState, d.SourceId, null, "a cancelled deposit is not retained (ECON-D036)"); continue; }
                var id = next++;
                var start = d.Beginning?.Minutes ?? now;
                var due = d.Due?.Minutes ?? throw new ArgumentException($"deposit {d.SourceId} has no due time");
                deposits.Add(new(id, d.Corpus, d.Interest, d.MinimumInterestRate ?? BankTimers.DepositRate(GameTime.Year), start, due, d.AutoContinue ?? true, false,
                    AssetDue(d.SourceId, EconomyHandlers.DepositDue(id), due)));
            }
            var state = new BankState(loans.ToImmutable(), deposits.ToImmutable(), 0, 0, next);
            state = state with
            {
                TotalDebt = state.Loans.Aggregate(0L, (t, l) => checked(t + BankTimers.AmountDue(l))),
                TotalDeposit = state.Deposits.Aggregate(0L, (t, d) => checked(t + BankTimers.AmountDue(d))),
            };
            if (state.TotalDebt != b.TotalDebt || state.TotalDeposit != b.TotalDeposit)
                Note(LegacyPortNoteKind.Recomputed, b.SourceId, null,
                    $"bank totals recomputed from the instruments: debt {b.TotalDebt} → {state.TotalDebt}, deposits {b.TotalDeposit} → {state.TotalDeposit}");
            return state;
        }

        private ScheduledAction AssetDue(int asset, string handler, long due)
        {
            var entry = oneShots[asset].FirstOrDefault(e => !consumed.Contains(e.SourceId) && e.Handler.Method == "onDue");
            if (entry is not null && entry.Due.Minutes == due)
            {
                consumed.Add(entry.SourceId);
                var action = new ScheduledAction(entry.InsertionId, entry.InsertionId, due, handler, 0);
                pending.Add(action);
                return action;
            }
            return Register(handler, due, 0, asset, "the instrument's due time");
        }

        // Economy (StockCompanyModule): business types and companies by ID in the bundled declaration
        // order, the economy trend, EventManager.nextX_Day and the two six-hourly updates. ExAV marks the
        // proper price [NonSerialized] and re-accounts on every load (StockCompanyModule.onNewWorld →
        // Economy.runEconomy); the import does the same once (StockEconomy.UpdateAccounts).
        private StockMarketState? Stocks()
        {
            if (w.StockMarket is not { } m) return null;
            var content = profile.StockMarket ?? throw new ArgumentException("the profile has no stock market content");
            var types = m.BusinessTypes.ToDictionary(t => t.Id, StringComparer.Ordinal);
            var companies = m.Companies.ToDictionary(c => c.Id, StringComparer.Ordinal);
            if (types.Count != content.Businesses.Length || companies.Count != content.Companies.Length ||
                content.Businesses.Any(b => !types.ContainsKey(b.Id)) || content.Companies.Any(c => !companies.ContainsKey(c.Id)))
                throw new ArgumentException("the saved stock market does not list the bundled business types and companies");
            var businesses = content.Businesses.Select(b => new StockMarketBusiness(b.Id, types[b.Id].MarketScale, Trend(types[b.Id].Trend))).ToImmutableArray();
            var listed = content.Companies.Select(d =>
            {
                var c = companies[d.Id]; var s = c.Stock;
                var spent = s.MoneySpend;
                if (s.Own == 0 && spent != 0)
                {
                    Note(LegacyPortNoteKind.UnrepresentedState, c.SourceId, null, $"company {c.Id}: money spent {spent} with no shares held is cleared");
                    spent = 0;
                }
                return new StockMarketCompany(c.Id, c.Capital, c.SalesIdeal, c.Brand, c.Marketing, c.Quality, c.Rationality, c.Development, Trend(c.Trend),
                    s.Total, s.InMarket, s.Own, Math.Max(0, spent), s.DividendUnit, s.CurrentPriceUnit, s.CurrentPriceUnit, Candle(s.Today),
                    Log(s.Daily, c.Id), Log(s.Monthly, c.Id));
            }).ToImmutableArray();
            if (m.NextEventDays.Count != StockMarketState.EventFrequencies)
                throw new ArgumentException($"the stock market has {m.NextEventDays.Count} event days, expected {StockMarketState.EventFrequencies}");
            ImmutableArray<long> days = [.. m.NextEventDays.Select(d => Math.Max(0, d))];
            var major = StockTimer(m.MajorHandle, "onMajorUpdate", EconomyHandlers.StockMajor, StockMarketState.MajorPhase, m.SourceId);
            var minor = StockTimer(m.MinorHandle, "onMinorUpdate", EconomyHandlers.StockMinor, StockMarketState.MinorPhase, m.SourceId);
            var state = new StockMarketState(Trend(m.BusinessTrend), days, businesses, listed, major, minor, []);
            Note(LegacyPortNoteKind.Recomputed, m.SourceId, null, "stock accounts recomputed as ExAV does on load (proper prices, dividends, company trends)");
            return StockEconomy.UpdateAccounts(state, content);

            static StockMarketTrend Trend(LegacyTrend t) => new(t.CurrentLevel, t.TurningLevel, Math.Clamp(t.TargetLevel, -StockMarketTrend.SafeRange, StockMarketTrend.SafeRange),
                t.Velocity, Math.Max(1, t.Steps));
            static StockMarketCandle Candle(LegacyStockPrice p) => new(p.Start, p.High, p.Low, p.End);
            static ImmutableArray<StockMarketCandle> Log(IReadOnlyList<LegacyStockPrice> log, string id) => log.Count == StockMarketCompany.LogLength
                ? [.. log.Select(Candle)] : throw new ArgumentException($"company {id} price log has {log.Count} entries, expected {StockMarketCompany.LogLength}");
        }

        /// <summary>Economy.onMajorUpdate/onMinorUpdate (every six hours). The port runs them at 01:00 and
        /// 04:00 phases; a timer off its phase moves to the next phase boundary.</summary>
        private ScheduledAction StockTimer(LegacyTimerHandle? handle, string method, string handler, long phase, int market)
        {
            var timer = handle is { } h && repeated.TryGetValue(h.RepeatedTimerId, out var t) ? t
                : w.Clock.RepeatedTimers.FirstOrDefault(x => x.Handler.DeclaringType == EconomyType && x.Handler.Method == method && repeatedEntries.ContainsKey(x.SourceId));
            const long interval = StockMarketState.UpdateInterval;
            if (timer is null || !repeatedEntries.TryGetValue(timer.SourceId, out var entry))
            {
                var next = now - now % interval + phase;
                while (next <= now) next += interval;
                return Register(handler, next, interval, market, $"ExAV had no {method} timer queued");
            }
            consumed.Add(entry.SourceId);
            var due = entry.Due.Minutes;
            if (due % interval != phase)
            {
                var aligned = due - due % interval + phase;
                while (aligned <= now) aligned += interval;
                while (aligned - interval > now) aligned -= interval;
                Note(LegacyPortNoteKind.RealignedTimer, entry.SourceId, null, $"{handler} due {due} → {aligned} (the port's phase)");
                due = aligned;
            }
            var action = new ScheduledAction(entry.InsertionId, entry.InsertionId, due, handler, interval);
            pending.Add(action);
            return action;
        }

        private ImmutableArray<StadiumState> Stadiums(CityPart city)
        {
            var result = ImmutableArray.CreateBuilder<StadiumState>();
            var freeTrain10 = w.Profile.Id == LegacyProfileId.FreeTrain10;
            foreach (var s in w.Structures.Where(s => s.Stadium is not null).OrderBy(s => Identities[s.SourceId]))
            {
                var source = s.Stadium!;
                var owner = Identities[s.SourceId];
                var capacity = source.Capacity > 0 || !freeTrain10 ? source.Capacity
                    : city.Graph!.Profile.Structure(city.Graph.State.Structures.Single(x => x.Id == owner).Definition).Capacity;
                var ids = source.Games.OrderBy(g => g.SourceId).Select((g, i) => (g.SourceId, Id: (long)i + 1))
                    .ToDictionary(p => p.SourceId, p => p.Id);
                if (source.FutureGameIds.Concat(source.PastGameIds).Any(id => !ids.ContainsKey(id)))
                    throw new ArgumentException($"stadium {s.SourceId} has an unresolved game");
                var games = ImmutableArray.CreateBuilder<StadiumGame>();
                var past = source.PastGameIds.ToHashSet();
                foreach (var g in source.Games.OrderBy(g => ids[g.SourceId]))
                {
                    var gameId = ids[g.SourceId];
                    var opponent = Array.FindIndex(StadiumOpponentNames, name => name == g.OpponentName);
                    if (freeTrain10 && g.OpponentPopularity == 0)
                    {
                        // FreeTrain 1.0 OpponentTeam had no popularity and a smaller 11-team table (including strength 80).
                        if (opponent < 0) opponent = Enumerable.Range(0, StadiumOpponents.All.Length)
                            .OrderBy(i => Math.Abs(StadiumOpponents.All[i].Strength - g.OpponentStrength)).First();
                    }
                    else
                    {
                        if (opponent < 0) opponent = Enumerable.Range(0, StadiumOpponents.All.Length).FirstOrDefault(i =>
                            StadiumOpponents.All[i].Strength == g.OpponentStrength && StadiumOpponents.All[i].Popularity == g.OpponentPopularity, -1);
                        if (opponent < 0) throw new ArgumentException($"stadium game {g.SourceId} has an unknown opponent");
                        if (StadiumOpponents.All[opponent].Strength != g.OpponentStrength ||
                            StadiumOpponents.All[opponent].Popularity != g.OpponentPopularity)
                            throw new ArgumentException($"stadium game {g.SourceId} has inconsistent opponent data");
                    }
                    if (g.OpponentName != StadiumOpponentNames[opponent])
                        Note(LegacyPortNoteKind.UnrepresentedState, g.SourceId, s.BaseLocation, "stadium opponent name is not in the port's source-name table");
                    var play = OneShot(g.SourceId, "freetrain.world.soccerstadium.Game", "onGameDate", EconomyHandlers.GamePlay(owner, gameId));
                    var timeout = OneShot(g.SourceId, "freetrain.world.soccerstadium.Game", "onTimeout", EconomyHandlers.GameTimeout(owner, gameId));
                    var start = OneShot(g.SourceId, "freetrain.world.soccerstadium.Game", "onStartAudienceReturn", EconomyHandlers.GameReturnStart(owner, gameId));
                    var end = OneShot(g.SourceId, "freetrain.world.soccerstadium.Game", "onEndAudienceReturn", EconomyHandlers.GameReturnEnd(owner, gameId));
                    StadiumResult? played = null;
                    if (g.Score is { } score)
                    {
                        var parts = score.Split('-');
                        if (parts.Length != 2 || !int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var home) ||
                            !int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var away))
                            throw new ArgumentException($"stadium game {g.SourceId} has an invalid score");
                        var returning = freeTrain10 && g.ReturningAudience == 0
                            ? (start is null && end is not null ? g.Audience / 3 : StadiumState.BaseAudience) : g.ReturningAudience;
                        played = new(new(home, away), g.Audience, returning);
                    }
                    if (played is not null && !past.Contains(g.SourceId) && timeout is null && end is null)
                        continue; // An expired game with no remaining action is not part of the port state.
                    if (played is null && play is null)
                        throw new ArgumentException($"stadium game {g.SourceId} has no play callback");
                    games.Add(new(gameId, opponent, g.Date.Minutes, played, play, timeout, start, end));
                }
                var decay = Repeated(source.RepeatHandle, EconomyHandlers.StadiumDecay(owner), StadiumState.DecayInterval)
                    ?? TimersOf(s.SourceId, "onClock").Select(t => RepeatedById(t.SourceId, EconomyHandlers.StadiumDecay(owner), StadiumState.DecayInterval)).FirstOrDefault(a => a is not null)
                    ?? throw new ArgumentException($"stadium {s.SourceId} has no decay callback");
                var newYear = OneShot(s.SourceId, "freetrain.world.soccerstadium.StadiumStructure", "onNewYear", EconomyHandlers.StadiumNewYear(owner))
                    ?? (freeTrain10 ? Register(EconomyHandlers.StadiumNewYear(owner), now + ((13 - new GameTime(now).Month) * 30 + 5) * GameTime.Day, 0, s.SourceId,
                        "FreeTrain 1.0 stadium had no new-year callback")
                    : throw new ArgumentException($"stadium {s.SourceId} has no new-year callback"));
                result.Add(new(owner, source.StadiumName, source.TeamName, capacity,
                    source.Strength, source.Popularity, source.Matches, source.Wins, source.Draws,
                    source.Base, source.Entering, games.ToImmutable(),
                    source.PastGameIds.Select(id => ids[id]).ToImmutableArray(), ids.Count + 1, decay, newYear));
            }
            return result.ToImmutable();
        }
    }
}
