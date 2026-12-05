using System.Text.Json;
using Xunit;
namespace FreeTrain.Online.Tests;
// P7-32: the small EXAV-CITY scene is built only through production preview/
// commit operations and the construction lifecycle, then runs the seven-day
// service/development companion with an exactly reopened twin. The medium,
// large and full-extent scenes use the same code through the probe CLI
// (`--city-capacity`); see doc/web-parity-city-capacity.md.
// P8-03 re-pinned the hashes for the Save12 format only (verified identical with
// saveVersion 11 and the all-zero fifth genre history removed).
// P8-05 re-pinned them for Save13 only (every previous hash was reproduced
// exactly with saveVersion rewritten to 12; worlds without economy are unchanged).
// P8-13 re-pinned them for the bundled catalog identity only: the stock market data
// changed the catalog hash every save names, and substituting the previous hash
// before hashing reproduced every previous value exactly.
public class CityCapacityTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // Construction-performance guard (tmp/city-construction-performance-checklist.md):
    // canonical save hashes at each wave minute and the accepted minute, and the
    // seven-day continuation, generated before the optimizations.
    static readonly string[] Checkpoints =
    [
        "wave0-start 1980 9748f9cecfd01a42f925c6cef5f9b2fbddbf183bc850b5b8f8f920536c1bcf5c",
        "wave0-placed 1980 1eec4acfa97fa03983d57865bec8dd83d499291976a01780e6a79cbdccc1ca5f",
        "wave1-start 3420 55592f542b412dd932d86b30b168c3976a03f82a8ca61abc342b408c647a4c5c",
        "wave1-placed 3420 d8adafb4711da66ac960b0f383f0586077a7c51b87bc1bbf9ebe428f2c349c92",
        "wave2-start 4860 4d7231f4e342edca1a7097c2c596de701ffbe55685ae0639065c418aa7fce02b",
        "wave2-placed 4860 6518b319506bad6b99a130ec5e2510e9f81e3dfa9c2043f9c87019b9c1e4426d",
        "wave3-start 6300 3edafe7177d430d29054cfd64e9f3d8e19b343509bf3b53d90bc16f8669dc008",
        "wave3-placed 6300 247a3fa0fa8e325e4bbcb6bff14d98d1fdbe66f340a731796a199445bb4cbeb0",
        "accepted 8580 6196e691588e3b4eb63b16c4533b10331b75b8f4a8c528b67f27a78dbb1c6f4b",
    ];
    const string AcceptedSha256 = "6196e691588e3b4eb63b16c4533b10331b75b8f4a8c528b67f27a78dbb1c6f4b";
    const string ExpectedSha256 = "98008765933c8419a034a843f8508b54d2333e8fb996742f41d2e6860ccbb40e";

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
}
