using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace FreeTrain.Online.Tests;

internal static class CapacitySaveValidation
{
    public static void AssertSmallCitySave(string path, string expectedSha256)
    {
        var save = JsonNode.Parse(File.ReadAllBytes(path))!;
        var stations = save["mixed"]!["stationGraph"]!["buildings"]!.AsArray();
        var station = Assert.Single(stations, row => row!["id"]!.GetValue<string>() == "156");
        var imports = station!["imports"]!;

        // The small city's station 156 (ST 5) has a platform-dependent Math.Pow
        // result at the weekly rollover. Only this average uses two decimal places.
        // STRETCH-WEATHER: precipitation reduces discretionary passenger demand by 10%,
        // moving station 156's weekly average from 1.33 to 1.32 (~1.3179).
        const double expectedAverage = 1.32;
        Assert.Equal(expectedAverage, imports["lastWeekPerDay"]!.GetValue<double>(), precision: 2);
        imports["lastWeekPerDay"] = expectedAverage;

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(save.ToJsonString())));
        Assert.Equal(expectedSha256, digest);
    }
}
