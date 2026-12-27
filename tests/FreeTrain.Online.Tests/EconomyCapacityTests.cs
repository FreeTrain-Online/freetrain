using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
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
// STRETCH-WEATHER re-pinned FilledSha256 and FinalSha256 for the always-active
// deterministic weather state and 10% discretionary demand dip.
public class EconomyCapacityTests(ITestOutputHelper output)
{
    const string FilledSha256 = "6c3dece0dcf63a1265cd7d54bb7f87effbf219508af16e6b906cbdc8c909e6a3";
    const string FinalSha256 = "ab229d7d15d572edb8cfe883f2d426ea5799ebc9252d5043486b984fc0c282f0";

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
            CapacitySaveValidation.AssertSmallCitySave(Path.Combine(directory, "filled.json"), FilledSha256);
            CapacitySaveValidation.AssertSmallCitySave(Path.Combine(directory, "world.json"), FinalSha256);
            var final = r.GetProperty("final").GetProperty("census");
            Assert.Equal(fill.GetProperty("placed").GetInt32(), final.GetProperty("stadiums").GetInt32());
            // Production quotes and commands on the loaded city all succeed.
            foreach (var name in new[] { "stockBuy", "stockSell", "bankDeposit", "bankBorrow", "bankRepay", "bankCancel", "stadiumReinforce", "stadiumPublicize" })
                Assert.All(r.GetProperty("commands").GetProperty(name).GetProperty("results").EnumerateArray(), x => Assert.Equal("accepted", x.GetString()));
        }
        finally { if (parent == null && Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    // P8-28: P8-26 recorded an 8,193rd instrument as admitted. The probe's small fill loop
    // had advanced its counter by 64 after opening 16, so that world held 8,096 instruments
    // and the extra one was the 8,097th. Here the bank holds exactly the wire limit, which
    // saves and reopens, and one more instrument is refused by admission and by the writer.
    [Fact]
    public void BankAssetLimitRefusesTheNextInstrument()
    {
        var world = EconomyStateTests.CityWorld();
        var clock = Clock.Restore(new(EconomyPersistenceTests.Built,1,[]),null,h => EconomyHandlers.IsEconomy(h) ? () => {} : null);
        var bank = BankState.Empty;
        for (int i = 0; i < EconomyWire.MaximumBankAssets / 2; i++)
        {
            bank = BankTimers.OpenLoan(bank,1_000,BankTimers.WarningLead + 30,clock).State;
            bank = BankTimers.OpenDeposit(bank,1_000,90,clock).State;
        }
        MixedSessionState State(BankState b)
        {
            var economy = new EconomyState(new([],[]),b,null,[]);
            var construction = new MixedConstructionState(world).ReplaceEconomy(world.Revision,new(economy),[],clock.Time,EconomyOperations.BankBorrow);
            var t = world.Terrain;
            var provenance = TerrainProvenance.From(new EmptyWorldRequest(WorldCreationProfile.Id,t.Name,
                new(t.Space.HorizontalSize,t.Space.VerticalSize,t.Space.Levels),t.WaterLevel));
            return new(construction,provenance,clock:clock.Capture(),revision:construction.World.Revision);
        }
        var full = State(bank);
        Assert.Equal(EconomyWire.MaximumBankAssets,bank.Loans.Length + bank.Deposits.Length);
        MixedWire.ValidateAdmission(full);
        var bytes = SaveCodec.Write(full);
        var reopened = SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(bytes,SaveCodec.Write(reopened));

        var over = State(BankTimers.OpenLoan(bank,1_000,BankTimers.WarningLead + 30,clock).State);
        Assert.Equal("saveTooLarge",Assert.Throws<InvalidDataException>(() => MixedWire.ValidateAdmission(over)).Message);
        Assert.Equal("saveTooLarge",Assert.Throws<InvalidDataException>(() => SaveCodec.Write(over)).Message);
    }
}
