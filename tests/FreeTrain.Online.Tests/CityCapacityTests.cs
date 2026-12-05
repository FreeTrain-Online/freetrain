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
// P8-14 re-pinned them for the stock market that every bundled mixed world now
// opens on its first minute (ECON-D037): with the opening disabled in a disposable
// diagnostic copy, every previous value was reproduced exactly; the saves differ
// only by the market, its two callbacks, the shifted registrations and revisions
// and the stock streams.
public class CityCapacityTests(Xunit.Abstractions.ITestOutputHelper output)
{
    // Construction-performance guard (tmp/city-construction-performance-checklist.md):
    // canonical save hashes at each wave minute and the accepted minute, and the
    // seven-day continuation, generated before the optimizations.
    static readonly string[] Checkpoints =
    [
        "wave0-start 1980 9748f9cecfd01a42f925c6cef5f9b2fbddbf183bc850b5b8f8f920536c1bcf5c",
        "wave0-placed 1980 1eec4acfa97fa03983d57865bec8dd83d499291976a01780e6a79cbdccc1ca5f",
        "wave1-start 3420 778dd3dd9df0341b5cbf04f0eecdaab8739c50d3d45a3d16ce286de3d90dafd3",
        "wave1-placed 3420 dfc57df9e3b240cfc34ee2b53eaf7b3ea4cdd8313bbcb23814c588018efb16ac",
        "wave2-start 4860 e5610ce35bcacdcf0dab5c6c9d6737f8fcc7b1ab72aad72647c3cb3035ef540e",
        "wave2-placed 4860 25e0aa41dba118dbc7a3cbe51ce2f3930b5090b18cf28d6c46a5df93c6b678d5",
        "wave3-start 6300 e5a7b9183822f15a1453cbf50b226da0a35ffda8449cfa1b76c7f135e3880938",
        "wave3-placed 6300 76b071e2e29bb0202ea8e00a6f21f0a61ce509fc8b9cb471064f2ed789432265",
        "accepted 8580 630fe3888365bf048168766805ab626d143af6c7dd932f37e1541c71d6ecae88",
    ];
    const string AcceptedSha256 = "630fe3888365bf048168766805ab626d143af6c7dd932f37e1541c71d6ecae88";
    const string ExpectedSha256 = "379d0408552cd1a3aa9dabc659ae909cd9b777e004d6f230816956bda67ed859";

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
