using System.Text.Json;
using Xunit;
namespace FreeTrain.Online.Tests;
// P7-32: the small EXAV-CITY scene is built only through production preview/
// commit operations and the construction lifecycle, then runs the seven-day
// service/development companion with an exactly reopened twin. The scene comes
// from CapacityCityScene (FreeTrain.Online.Scenarios), which the probe CLI
// (`--city-capacity`) uses for the medium, large and full-extent scenes; see
// doc/web-parity-city-capacity.md. The pinned hashes below therefore also pin
// what CapacityCityScene.Build returns without the probe.
// P8-03 re-pinned the hashes for the Save12 format only (verified identical with
// saveVersion 11 and the all-zero fifth genre history removed).
// P8-05 re-pinned them for Save13 only (every previous hash was reproduced
// exactly with saveVersion rewritten to 12; worlds without economy are unchanged).
// P8-13 re-pinned them for the bundled catalog identity only: the stock market data
// changed the catalog hash every save names, and substituting the previous hash
// before hashing reproduced every previous value exactly.
// P8-14 re-pinned them for the stock market that every bundled mixed world now
// opens on its first minute (ECON-D037): with the opening disabled in a disposable
// diagnostic copy, every previous value was reproduced exactly; the saves differ
// only by the market, its two callbacks, the shifted registrations and revisions
// and the stock streams.
// P8-16 re-pinned them for Save14 only: with saveVersion rewritten to 13 and
// the stock news log removed (and an empty log restored on reopen) in a
// disposable diagnostic copy of SaveCodec, every previous value was reproduced
// exactly; the news log changes no other state.
// STRETCH-WEATHER re-pinned the hashes from wave2-start (4860) onward for the
// always-active deterministic weather state and 10% discretionary demand dip.
public class CityCapacityTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // Construction-performance guard (tmp/city-construction-performance-checklist.md):
    // canonical save hashes at each wave minute and the accepted minute, and the
    // seven-day continuation, generated before the optimizations.
    static readonly string[] Checkpoints =
    [
        "wave0-start 1980 9aeaa0f006dea8900fce55f8c1f7e5b7430c38e0e65313612c8a31890bea2ffe",
        "wave0-placed 1980 e02c9093f630ae2ae029bb1b122100db434e104efe1a1da6f44cb36413fb9d17",
        "wave1-start 3420 fabe4c37d4a8e698d89e9bbf52f0ccf41b0e5bfca02db045ec91f655db994714",
        "wave1-placed 3420 950cfdd6c8940f0f3e6c680ec9e6811d109e9dcf69710707412e0bd4d2ea5f90",
        "wave2-start 4860 f1b2b6d4cc62efc9a9912a0bc55b12961b289d28b3c8c754f11add8246af96a6",
        "wave2-placed 4860 13e4a6bd4addab67374d78a1e923e97d1887cf147ca33463856562ff6721c90a",
        "wave3-start 6300 fd94cb421266a7e9172caf1376f225da51461634f9421ef45c7de7b06f484327",
        "wave3-placed 6300 5cc5f35073358ad6364724115bec7603407b767f0e3cb3be9d85182398a923f2",
        "accepted 8580 36f5604f09c980cc2f2a3c8a3cda3f50e699e177f508e6fc1cc742b408ab687e",
    ];
    const string AcceptedSha256 = "36f5604f09c980cc2f2a3c8a3cda3f50e699e177f508e6fc1cc742b408ab687e";
    const string ExpectedSha256 = "cb2c4da98d181cec6d12108f26fab37df86b653cf1d6517fe3fc3fed80e9f57d";

    [Fact]
    public void P7_32_small_mixed_city_meets_its_budget_completes_construction_and_continues_exactly_for_seven_days()
    {
        var parent=Environment.GetEnvironmentVariable("FREETRAIN_CITY_CAPACITY_FIXTURES");
        var directory=parent==null?Path.Combine(Path.GetTempPath(),"city-capacity-"+Guid.NewGuid()):Path.Combine(parent,"small");
        try
        {
            CityCapacity.Run("small",directory);
            using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory,"measurement.json")));
            var r=doc.RootElement;var accepted=r.GetProperty("accepted");
            Assert.Equal(8,r.GetProperty("stations").GetInt32());
            Assert.Equal(8,r.GetProperty("trains").GetInt32());
            Assert.Equal(32,r.GetProperty("cars").GetInt32());
            Assert.Equal(200,accepted.GetProperty("structures").GetInt32());
            Assert.Equal(0,accepted.GetProperty("sites").GetInt32());
            Assert.Equal(128,accepted.GetProperty("roadCells").GetInt32());
            Assert.True(accepted.GetProperty("listeners").GetInt32()>0);
            // Wire JSON writes Int64 as a string.
            Assert.Equal(CityCapacity.AcceptedMinute.ToString(System.Globalization.CultureInfo.InvariantCulture),accepted.GetProperty("minute").GetString());
            var build=r.GetProperty("build");
            var checkpoints=build.GetProperty("checkpoints").EnumerateArray().Select(c=>c.GetString()!).ToArray();
            foreach(var c in checkpoints) output.WriteLine(c);
            output.WriteLine($"save {r.GetProperty("saveSha256").GetString()} expected {r.GetProperty("expectedSha256").GetString()}");
            Assert.Equal(Checkpoints,checkpoints);
            Assert.Equal(AcceptedSha256,r.GetProperty("saveSha256").GetString());
            CapacitySaveValidation.AssertSmallCitySave(Path.Combine(directory, "world.json.expected"), ExpectedSha256);
            Assert.Equal(build.GetProperty("placeableDefinitions").GetInt32(),build.GetProperty("instantiatedDefinitions").GetInt32());
            Assert.Equal(0,build.GetProperty("rejected").GetArrayLength());
            Assert.Equal(24*60,r.GetProperty("ticks").GetArrayLength());
            Assert.Contains(r.GetProperty("ticks").EnumerateArray(),t=>t.GetProperty("midnight").GetBoolean());
            Assert.Contains(r.GetProperty("ticks").EnumerateArray(),t=>t.GetProperty("development").GetBoolean());
            Assert.Equal(CityCapacity.CompanionDays,r.GetProperty("days").GetArrayLength());
        }
        finally { if(parent==null&&Directory.Exists(directory))Directory.Delete(directory,true); }
    }

    [Fact]
    public void Capacity_city_scene_build_stops_when_cancelled()
    {
        using var cancel=new CancellationTokenSource();cancel.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(()=>FreeTrain.Online.Scenarios.CapacityCityScene.Build("small",cancel:cancel.Token));
    }
}
