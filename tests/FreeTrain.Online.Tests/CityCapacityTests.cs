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
public class CityCapacityTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // Construction-performance guard (tmp/city-construction-performance-checklist.md):
    // canonical save hashes at each wave minute and the accepted minute, and the
    // seven-day continuation, generated before the optimizations.
    static readonly string[] Checkpoints =
    [
        "wave0-start 1980 cfd78a4467a40efa26cc55df9a8a62834866ff1b2d5763cd49490df7a3e91a54",
        "wave0-placed 1980 3dc4657152f01c8d40c7a0ae0e20991bfcf71e11ec4b2f9490d81eeb91d47960",
        "wave1-start 3420 9dd2d1fd87dd1e5b6b822f611c939a7f1abbc42cda64a484680564853032dd82",
        "wave1-placed 3420 50fc4744ade604b4bad1dab7ac203812fa436dcd5df95a9f35748b3f48789043",
        "wave2-start 4860 1ad2638f84837fcfa3d757adf7a27c81d417bb4fd5ebf8a738db4adcffbf84e1",
        "wave2-placed 4860 9933629d61a31a72f7f2bb2e038ca2468ca49b4decc74fd11462971f68c40a97",
        "wave3-start 6300 2da8b0942d230d0d0f87a8a00fc321b61c29458e5d84cd526e2aeb0712e3d479",
        "wave3-placed 6300 67baec651d98f61543744b3a76ec4220870dfe92bbf13ad41f262848d624f5be",
        "accepted 8580 7e0bf2414edfa8f021dc95aaff84edf58b83e4da5726ae0298f74214ea32c6c2",
    ];
    const string AcceptedSha256 = "7e0bf2414edfa8f021dc95aaff84edf58b83e4da5726ae0298f74214ea32c6c2";
    const string ExpectedSha256 = "b02d8dbbc126aabb967d0cd7763bab9b05e3d7fb0e3be3c307701f67b20bde8b";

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
