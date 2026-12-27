using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

public class WeatherTests
{
    private static MixedSessionState NewSession(int seed = 7, long startMinute = GameTime.StartMinute, WeatherState? weather = null)
    {
        var profile = RailwayProfiles.Bundled;
        var request = new EmptyWorldRequest(WorldCreationProfile.Id, "Weather", new(16, 16, 4), 1);
        var terrain = TerrainWorld.Empty(request, profile.Terrain);
        var world = new MixedWorld(profile, terrain, terrain.Spatial.Capture(), [], []);
        var provenance = TerrainProvenance.From(request);
        return new MixedSessionState(new(world), provenance, clock: new(startMinute, 0, []), random: new RandomStreams(seed).Capture(), weather: weather);
    }

    [Fact]
    public void Weather_transitions_only_on_six_hour_boundaries_and_matches_seasonal_precipitation()
    {
        var state = WeatherState.Clear;
        var sawRain = false;
        var sawSnow = false;
        var clearFromCap = false;

        // Walk two full years across every minute of 6h blocks (plus off-boundary check).
        for (long minute = 0; minute < 2 * GameTime.Year; minute += GameTime.Hour)
        {
            var time = new GameTime(minute);
            var next = WeatherModel.Advance(state, time, worldSeed: 42);
            if (minute % WeatherModel.EvaluationInterval != 0)
            {
                Assert.Same(state, next);
                continue;
            }
            if (next.Kind == WeatherKind.Rain)
            {
                Assert.InRange(time.Month, 3, 11);
                sawRain = true;
            }
            else if (next.Kind == WeatherKind.Snow)
            {
                Assert.True(time.Month is 12 or 1 or 2);
                sawSnow = true;
            }
            if (state.Kind != WeatherKind.Clear && next.Kind == WeatherKind.Clear && minute - state.ChangedMinute >= WeatherModel.MaximumPrecipitationDuration)
                clearFromCap = true;
            if (next != state) Assert.Equal(minute, next.ChangedMinute);
            state = next;
        }

        Assert.True(sawRain, "Expected rain during March–November.");
        Assert.True(sawSnow, "Expected snow during December–February.");
        _ = clearFromCap;

        // Verify explicit 72-hour maximum duration cap regardless of RNG roll.
        var aprilStart = 90 * GameTime.Day; // April 1, 00:00
        var longRain = new WeatherState(WeatherKind.Rain, aprilStart);
        var capped = WeatherModel.Advance(longRain, new(aprilStart + WeatherModel.MaximumPrecipitationDuration), worldSeed: 1);
        Assert.Equal(WeatherKind.Clear, capped.Kind);
        Assert.Equal(aprilStart + WeatherModel.MaximumPrecipitationDuration, capped.ChangedMinute);
    }

    [Fact]
    public void Discretionary_population_dips_10_percent_during_precipitation_while_commuters_stay_steady()
    {
        var noon = new GameTime(GameTime.StartMinute + 4 * GameTime.Hour); // April 1, 12:00
        var leisure = new Population("LeisureLandPopulation", Base: 1000);
        var shopper = new Population("ShopperPopulation", Base: 1000);
        var office = new Population("OfficePopulation", Base: 1000);
        var residential = new Population("ResidentialPopulation", Base: 1000);
        var combo = new Population("CombinationPopulation", Children: [office, shopper]);

        var leisureClear = leisure.Outgoing(noon, WeatherKind.Clear);
        Assert.True(leisureClear > 0);
        Assert.Equal(leisureClear * 9 / 10, leisure.Outgoing(noon, WeatherKind.Rain));
        Assert.Equal(leisureClear * 9 / 10, leisure.Outgoing(noon, WeatherKind.Snow));

        var shopperClear = shopper.Outgoing(noon, WeatherKind.Clear);
        Assert.True(shopperClear > 0);
        Assert.Equal(shopperClear * 9 / 10, shopper.Outgoing(noon, WeatherKind.Rain));

        Assert.Equal(office.Outgoing(noon, WeatherKind.Clear), office.Outgoing(noon, WeatherKind.Rain));
        Assert.Equal(residential.Outgoing(noon, WeatherKind.Clear), residential.Outgoing(noon, WeatherKind.Snow));
        Assert.Equal(office.Outgoing(noon, WeatherKind.Clear) + shopperClear * 9 / 10, combo.Outgoing(noon, WeatherKind.Rain));
    }

    [Fact]
    public void Stadium_attendance_dips_10_percent_during_rain_or_snow()
    {
        var profile = RailwayProfiles.Bundled;
        var stadiumDef = profile.City!.Structures.Single(d => d.Kind == CityStructureKind.Stadium);
        var clearClock = new Clock(GameTime.StartMinute, resolve: _ => () => { });
        var rainClock = new Clock(GameTime.StartMinute, resolve: _ => () => { });
        var clearRandom = new RandomStreams(11);
        var rainRandom = new RandomStreams(11);

        var clearStadium = StadiumSeason.Open(1, 40_000, stadiumDef.Price(stadiumDef.MinimumHeight), clearClock, clearRandom["stadium"]).State;
        var rainStadium = StadiumSeason.Open(1, 40_000, stadiumDef.Price(stadiumDef.MinimumHeight), rainClock, rainRandom["stadium"]).State;
        var game = clearStadium.Games[0];

        // Advance both clocks to exact match minute.
        var c1 = new Clock(game.DateMinute, resolve: _ => () => { });
        var c2 = new Clock(game.DateMinute, resolve: _ => () => { });
        var clearResult = StadiumSeason.PlayGame(clearStadium, game.Id, game.PlayCallback!.HandlerId, c1, clearRandom["stadium"], WeatherKind.Clear);
        var rainResult = StadiumSeason.PlayGame(rainStadium, game.Id, game.PlayCallback!.HandlerId, c2, rainRandom["stadium"], WeatherKind.Rain);

        var clearAudience = clearResult.State.Games.Single(g => g.Id == game.Id).Result!.Audience;
        var rainAudience = rainResult.State.Games.Single(g => g.Id == game.Id).Result!.Audience;
        Assert.Equal(clearAudience * 9 / 10, rainAudience);
        Assert.Equal(rainAudience * 2000L, rainResult.Receipts[1].Amount);
    }

    [Fact]
    public void Save_v16_omits_default_weather_round_trips_active_weather_and_streams_live_patches()
    {
        // Default initial Clear weather omits the field (backward compatible with existing Save v16).
        var clearSession = NewSession();
        var clearBytes = SaveCodec.Write(clearSession);
        var clearDoc = JsonNode.Parse(clearBytes)!.AsObject();
        Assert.Null(clearDoc["mixed"]!["weather"]);
        var reloadedClear = SaveCodec.ReadWorld(clearBytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(WeatherState.Clear, reloadedClear.Weather);

        // Active weather persists in Save v16 and round-trips cleanly.
        var rainy = new WeatherState(WeatherKind.Rain, GameTime.StartMinute);
        var rainSession = NewSession(weather: rainy);
        var rainBytes = SaveCodec.Write(rainSession);
        var rainDoc = JsonNode.Parse(rainBytes)!.AsObject();
        Assert.Equal("rain", rainDoc["mixed"]!["weather"]!["kind"]!.GetValue<string>());
        Assert.Equal(GameTime.StartMinute.ToString(), rainDoc["mixed"]!["weather"]!["changedMinute"]!.GetValue<string>());
        var reloadedRain = SaveCodec.ReadWorld(rainBytes, TerrainProfiles.Resolve, RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(rainy, reloadedRain.Weather);

        // Live delta patches carry weather transitions.
        var beforeSnap = MixedWire.LiveSnapshot(clearSession, 1);
        var afterSnap = MixedWire.LiveSnapshot(rainSession, 1);
        var delta = StateDifference.Between(beforeSnap, afterSnap);
        Assert.Equal(new WeatherRead("rain", GameTime.StartMinute), delta.MixedPatch?.Weather?.Value);
    }
}
