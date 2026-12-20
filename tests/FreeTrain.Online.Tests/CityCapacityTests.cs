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
        "wave0-start 1980 92e6c870719cdd5a80de6e1a52f12465bad575f02857755a6b1ac00041527da5",
        "wave0-placed 1980 ee1ed5cc145bd51e6d4fcffc08b726883eb8dda24b9177951c66000812e669da",
        "wave1-start 3420 fc2532f38017223724af283e885d84ad0c8a817704ae11b6c40b9d4d9ebe60a5",
        "wave1-placed 3420 7c596d0f15c0ca2af2d210facadbd2ff41469373c8202438555920368d28a8a9",
        "wave2-start 4860 645f122c676c23332186cbbf915c53e858193c716eee9346ea60b78937344f09",
        "wave2-placed 4860 84c42e635d5aca16e02eea60e7df4f59db60f693eb7dde9c5af5ff4733374506",
        "wave3-start 6300 dd7e515a47cb050c852d75a63ae0b968b86d8c602486cd1231640cf950d78b39",
        "wave3-placed 6300 e84a58febd8e29c285d352b91318553c980cbeb99a77a12bb5fcaa54b7b985d2",
        "accepted 8580 b21e2c5393a44989f096ae89297e5abc12d7443d603e50d4106f2fccbacbe8a6",
    ];
    const string AcceptedSha256 = "b21e2c5393a44989f096ae89297e5abc12d7443d603e50d4106f2fccbacbe8a6";
    const string ExpectedSha256 = "f9d3be64a791a032618d785ecd06121ce0e59d25dc9c209b23d6e635d13caea1";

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
