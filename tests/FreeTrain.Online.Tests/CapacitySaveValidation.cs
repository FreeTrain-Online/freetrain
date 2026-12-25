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
        const double expectedAverage = 1.33;
        Assert.Equal(expectedAverage, imports["lastWeekPerDay"]!.GetValue<double>(), precision: 2);
        imports["lastWeekPerDay"] = expectedAverage;

        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(save.ToJsonString())));
        Assert.Equal(expectedSha256, digest);
    }
}
