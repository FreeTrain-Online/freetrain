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
public class CityCapacityTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // Construction-performance guard (tmp/city-construction-performance-checklist.md):
    // canonical save hashes at each wave minute and the accepted minute, and the
    // seven-day continuation, generated before the optimizations.
    static readonly string[] Checkpoints =
    [
        "wave0-start 1980 ee0bbf8fb717ce68e11b6b5afa275bda54a1597da95e2305478b08532601dcf7",
        "wave0-placed 1980 916213b4a4de2442a2db0f8a347718c5a8588f16e82390346e2b1441ad18a393",
        "wave1-start 3420 1f4785d7d61389d897c5b0ff83e1f3b090f2bda8374bdaa9d3186d33b46596ad",
        "wave1-placed 3420 620d4a7adc0132450cb6e3ca1f9c641cb98b19eb85d9763aaf3da6e8178121d9",
        "wave2-start 4860 c1f10eeaca2d14caa45a00e6457d20c6ba670694ff3aa7a33e4cab0221ab77f0",
        "wave2-placed 4860 3fe17621aad1ac8cc4775b8054f621da6a97f03f7c00d9d848b175169aa4bcdf",
        "wave3-start 6300 cc91ce293e34ad99ec696553cbdc159572ece488b7bc42465016db19814f2c4f",
        "wave3-placed 6300 fd649d53c16689458b6465db8e27119e27178aa8c2188f517467bb2fcbebcc36",
        "accepted 8580 d891eb89584d88b5199622cc169ca78a154fbd6765fa76665be31d118dd34ab2",
    ];
    const string AcceptedSha256 = "d891eb89584d88b5199622cc169ca78a154fbd6765fa76665be31d118dd34ab2";
    const string ExpectedSha256 = "d6910ed7c5ee4774956df8e38e2ffb534c96fc7ebcddd6c9f62acd4ad40a5afd";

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
            Assert.Equal(ExpectedSha256,r.GetProperty("expectedSha256").GetString());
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
