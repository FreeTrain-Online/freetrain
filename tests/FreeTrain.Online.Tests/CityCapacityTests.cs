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
        "wave0-start 1980 9aeaa0f006dea8900fce55f8c1f7e5b7430c38e0e65313612c8a31890bea2ffe",
        "wave0-placed 1980 3ed883b150c8c8ab32160af9be1f7711b2ff0b6b27f481a639412308e8c6d4b8",
        "wave1-start 3420 b26a6823a17d05cfecf9ea0b011537c146744c330cfe8f78ef19c04424b44031",
        "wave1-placed 3420 9f5218e91ca07f792d2ca86e863f36124df8689ed7fc194d4744e1b37c2541bb",
        "wave2-start 4860 01c8ed4a407dda2fbfcec8eaef7447312bb827666e39b3b0d75a7fe13c6a7043",
        "wave2-placed 4860 eedf9a88ab039f72520f5968fb72cc7ad1dbbb7edd00e7a38762f8110fcb0e98",
        "wave3-start 6300 d29372db5fa0135e98799ddf4346c1e9b2d0a4d04d75568002fd8aaab946119a",
        "wave3-placed 6300 b017c8f9c43f8440c5531d8af388f9effc594b375bf534dffb19a9f71ef4dcfc",
        "accepted 8580 b75e1b8d3070cbcec0351753c86d845c2a3b4022d6c568c4e4a2517caa43b8ae",
    ];
    const string AcceptedSha256 = "b75e1b8d3070cbcec0351753c86d845c2a3b4022d6c568c4e4a2517caa43b8ae";
    const string ExpectedSha256 = "e5829045a433ee30ef5311bb441e7fafb94dc1a4939b0e6137198f26248ee931";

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
