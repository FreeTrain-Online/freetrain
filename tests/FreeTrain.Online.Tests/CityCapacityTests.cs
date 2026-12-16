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
        "wave0-start 1980 eec864de7bbeaa2ed44b0fcf70e8d3c7af4456dfeebce34498cb55c7137b4374",
        "wave0-placed 1980 ab9d4f6905644d398081cb9b44612daf718d09c99dfff98cf7f76d0fbdde49f9",
        "wave1-start 3420 faf1b658a58aa38e8da07ce6a21a0a0c38b672d35bf2e605f5a7d94824249dcd",
        "wave1-placed 3420 f091045f4ffc8bcea8edd9dcdf5682d9e6079a11678997255c057b82586ea236",
        "wave2-start 4860 171ee90b25d77cd00dbe2d453e46a6a147f1a357eca4d6325dd69b10f206a5e9",
        "wave2-placed 4860 bbb9317360ce277c1f2da6d661ed1c6a519971358a99d0ee3de31764fadbf96a",
        "wave3-start 6300 10a45cd76500a5661aaac31095b9a39f8a4617eaa5974fc10a1e484faf549a7e",
        "wave3-placed 6300 612cc5abbc53ba94ab46d592c1093bff6067eb3facc9a48fa4239bc26f07c47b",
        "accepted 8580 c2a079974cf61c547f096cce86b4ac3b8e873937db772fb687d4d65a67b0273f",
    ];
    const string AcceptedSha256 = "c2a079974cf61c547f096cce86b4ac3b8e873937db772fb687d4d65a67b0273f";
    const string ExpectedSha256 = "86e4c56192adb1996c8ef9e9c0a057dbc27ed98223983a8ef3490391aa3ad510";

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
