using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using Xunit;

public class ContractTests
{
    public static IEnumerable<object[]> Fixtures() => Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "*.json")
        .Select(path => new object[] { path });

    [Theory, MemberData(nameof(Fixtures))]
    public void Shared_fixtures_round_trip_without_loss(string path)
    {
        var source = File.ReadAllText(path);
        var options = WireJson.CreateOptions();
        var serialized = Path.GetFileName(path) switch
        {
            "signal-status.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<SignalStatusRead>(source, options), options),
            "station-information.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<StationInformationRead>(source, options), options),
            "account-report.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<AccountReportRead>(source, options), options),
            "account-history.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<AccountHistoryReportRead>(source, options), options),
            "subsidiary-market.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<SubsidiaryMarketReportRead>(source, options), options),
            "land-value-map.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<LandValueMapRead>(source, options), options),
            "balance-sheet.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<BalanceSheetRead>(source, options), options),
            "preview-station-building.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<StationBuildingPreviewRead>(source, options), options),
            "preview-passage.json" or "preview-stairs.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<PassagePreviewRead>(source, options), options),
            "preview-thin-platform.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<ThinPlatformPreviewRead>(source, options), options),
            "preview-wide-platform.json" => JsonSerializer.Serialize(JsonSerializer.Deserialize<WidePlatformPreviewRead>(source, options), options),
            _ => JsonSerializer.Serialize(JsonSerializer.Deserialize<WireMessage>(source, options), options)
        };
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(source), JsonNode.Parse(serialized)), path);
    }

    [Theory]
    [InlineData("9223372036854775807", long.MaxValue)]
    [InlineData("-9223372036854775808", long.MinValue)]
    [InlineData("9007199254740993", 9007199254740993L)]
    public void Int64_values_preserve_every_digit(string text, long expected)
    {
        var options = WireJson.CreateOptions();
        Assert.Equal(expected, JsonSerializer.Deserialize<long>($"\"{text}\"", options));
        Assert.Equal($"\"{text}\"", JsonSerializer.Serialize(expected, options));
    }

    [Theory]
    [InlineData("9007199254740993")]
    [InlineData("\"9223372036854775808\"")]
    [InlineData("\"01\"")]
    [InlineData("\"+1\"")]
    [InlineData("\"-0\"")]
    public void Noncanonical_or_out_of_range_numbers_are_rejected(string json)
        => Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<long>(json, WireJson.CreateOptions()));
}
