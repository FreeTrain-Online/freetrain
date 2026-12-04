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
public class CityCapacityTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // Construction-performance guard (tmp/city-construction-performance-checklist.md):
    // canonical save hashes at each wave minute and the accepted minute, and the
    // seven-day continuation, generated before the optimizations.
    static readonly string[] Checkpoints =
    [
        "wave0-start 1980 c9c3bc791ba7400dc7e92642fa5d30a7c0ac13c511f2653ef5970230049ef6b4",
        "wave0-placed 1980 dc8d2cf1ad7e3df2cf11d2f31055bc033936d3345987b0ed4637ed60fdbb5076",
        "wave1-start 3420 8f51111cd2d288276a786667964ee24688949573be24f4594898e494e192fd9d",
        "wave1-placed 3420 45578773bf8b5d84fb18ee173ea0a50f3201c8659309501f1c9fbaf6d41b830a",
        "wave2-start 4860 56c92c39e605685ba2e4463c664de273453734b746bdac09a7bbaa90a2a10e48",
        "wave2-placed 4860 3ecc2c96911490b97e92f72a15546ef44ace1fb4a34a3ea0d1c7ee3c9ea51c71",
        "wave3-start 6300 46fa59f3596e2a76cfcfd398ae5c02141148c4d9fb7d5a7ceceb8e9e0b87081e",
        "wave3-placed 6300 1d012d3e3b50ae158782b891b707c79800a9b3fb56716e716bc5e9fd71ede337",
        "accepted 8580 5b5833b4ced580255c9a8a9058c3f4cdedd4109eae3d644ddbea0c7ddc4c12a0",
    ];
    const string AcceptedSha256 = "5b5833b4ced580255c9a8a9058c3f4cdedd4109eae3d644ddbea0c7ddc4c12a0";
    const string ExpectedSha256 = "0f14e1735acc4615c8554f74ba2da9c6a976273caa84902587c09d3aa9ac3565";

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
