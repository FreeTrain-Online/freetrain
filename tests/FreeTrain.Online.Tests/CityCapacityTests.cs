using System.Text.Json;
using Xunit;
namespace FreeTrain.Online.Tests;
// P7-32: the small EXAV-CITY scene is built only through production preview/
// commit operations and the construction lifecycle, then runs the seven-day
// service/development companion with an exactly reopened twin. The medium,
// large and full-extent scenes use the same code through the probe CLI
// (`--city-capacity`); see doc/web-parity-city-capacity.md.
public class CityCapacityTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // Construction-performance guard (tmp/city-construction-performance-checklist.md):
    // canonical save hashes at each wave minute and the accepted minute, and the
    // seven-day continuation, generated before the optimizations.
    static readonly string[] Checkpoints =
    [
        "wave0-start 1980 0d33746b9d5fc0ee5912ece4e2b19722465d62987ce4a21d202751c23d0842b5",
        "wave0-placed 1980 e05bdb91cb891f73bc9ed24926f2a5a2b5594fbe94113e3c551fb5440dbb05e2",
        "wave1-start 3420 e03c70725a22f85eacf934d50073f2a03c282d2131d003ce8e183ae5e8f219b2",
        "wave1-placed 3420 b93ceb275a40d6ba0b0d33b0359a2b28e2b2f0a54fb81ce4e0d90a9f32239981",
        "wave2-start 4860 c396df1ac36e9c9eea9d71219a269af5059d1c6f6ee20d22b243e565956d2fd9",
        "wave2-placed 4860 422d1fb24056c91ae2fb1116a1515efeb7659bd6ad480913ae01a103b1d53182",
        "wave3-start 6300 5a6fc46207c60965ea9f9bf0a98d259c3d71737e088218efe508f237785c6ce0",
        "wave3-placed 6300 51a5c07cb8e48bca0acf9eec95197f772e40ad3f7480b1c3435bd06de83361ea",
        "accepted 8580 d624e816090aabb6da07735f5aa72c0e93d6971e0a3710288867c57bb3fda9ae",
    ];
    const string AcceptedSha256 = "d624e816090aabb6da07735f5aa72c0e93d6971e0a3710288867c57bb3fda9ae";
    const string ExpectedSha256 = "46deeceeb4d9fab19cc2bf06f4576bb7adb02b3efe1a8c770a79d8513945c048";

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
