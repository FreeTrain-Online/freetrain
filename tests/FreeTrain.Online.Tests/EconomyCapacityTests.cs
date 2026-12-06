using System.Text.Json;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;
namespace FreeTrain.Online.Tests;

// P8-26: the economy capacity probe on the small EXAV-CITY scene (the medium and
// instrument-scale measurements are probe runs, see doc/web-parity-economy-capacity.md).
// The accepted P7-32 small city is loaded with a stadium, counter and explicit-term bank
// instruments and stock holdings, run through the production minute to Y1-01-21 12:00 with a
// reopened twin, and read through the production SessionHost quotes and commands.
// The hashes pin the economy load: the filled world and the end of the run.
public class EconomyCapacityTests(ITestOutputHelper output)
{
    const string FilledSha256 = "6f11f5142301c25d68d6f7697510169eba8b011c4782ad9adba5710e4a58c9c4";
    const string FinalSha256 = "b5b5e9ca0cba69d2d377ae309465bedb17cfa4f741a5c7ad55f9193adb0c452a";

    [Fact]
    public async Task P8_26_small_city_carries_the_economy_load_and_continues_exactly()
    {
        var parent = Environment.GetEnvironmentVariable("FREETRAIN_ECONOMY_CAPACITY_FIXTURES");
        var directory = parent == null ? Path.Combine(Path.GetTempPath(), "economy-capacity-" + Guid.NewGuid()) : Path.Combine(parent, "small-test");
        try
        {
            await EconomyCapacity.Run("small", directory, 12 * GameTime.Day + 12 * GameTime.Hour, scale: false);
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "measurement.json")));
            var r = doc.RootElement;
            output.WriteLine($"filled {r.GetProperty("filledSha256").GetString()} final {r.GetProperty("finalSha256").GetString()}");
            var fill = r.GetProperty("fill"); var census = fill.GetProperty("census");
            Assert.True(fill.GetProperty("placed").GetInt32() >= 1);
            Assert.Equal(8 + 64, census.GetProperty("loans").GetInt32());
            Assert.Equal(8 + 64, census.GetProperty("deposits").GetInt32());
            Assert.Equal(16, census.GetProperty("held").GetInt32());
            Assert.Equal(FilledSha256, r.GetProperty("filledSha256").GetString());
            Assert.Equal(FinalSha256, r.GetProperty("finalSha256").GetString());
            var final = r.GetProperty("final").GetProperty("census");
            Assert.Equal(fill.GetProperty("placed").GetInt32(), final.GetProperty("stadiums").GetInt32());
            // Production quotes and commands on the loaded city all succeed.
            foreach (var name in new[] { "stockBuy", "stockSell", "bankDeposit", "bankBorrow", "bankRepay", "bankCancel", "stadiumReinforce", "stadiumPublicize" })
                Assert.All(r.GetProperty("commands").GetProperty(name).GetProperty("results").EnumerateArray(), x => Assert.Equal("accepted", x.GetString()));
        }
        finally { if (parent == null && Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
