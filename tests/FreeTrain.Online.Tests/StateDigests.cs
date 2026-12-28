using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace FreeTrain.Online.Tests;

/// <summary>
/// Expected digests of deterministic game states, kept in tests/fixtures/state-digests.txt. A digest covers the
/// whole save except the save format version and the content pack versions, so only game state moves it.
/// To accept an intended change, or to write the states as readable JSON for a diff, see that file.
/// </summary>
internal static class StateDigests
{
    private const string List = "tests/fixtures/state-digests.txt";
    private static readonly object Gate = new();
    private static readonly string Root = FindRoot();
    private static bool Updating => Environment.GetEnvironmentVariable("FREETRAIN_UPDATE_STATE_DIGESTS") == "1";

    public static string Of(byte[] save) => Hash(State(save));

    public static void Check(string name, byte[] save)
    {
        var state = State(save);
        var actual = Hash(state);
        lock (Gate)
        {
            var path = Path.Combine(Root, List);
            var lines = File.ReadAllLines(path).ToList();
            var index = lines.FindIndex(l => l.StartsWith(name + " ", StringComparison.Ordinal));
            var expected = index < 0 ? null : lines[index][(name.Length + 1)..].Trim();
            if (actual == expected && !Updating) return;

            var readable = Path.Combine(Root, "TestResults", "state-digests", name.Replace('/', '-') + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(readable)!);
            File.WriteAllText(readable, state.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Assert.True(Updating, $"Game state '{name}' changed: expected {expected ?? "(not listed)"}, got {actual}. " +
                $"The new state is in {readable}. If the change is intended, follow {List}.");
            if (actual == expected) return;
            if (index < 0) lines.Add($"{name} {actual}"); else lines[index] = $"{name} {actual}";
            File.WriteAllLines(path, lines);
        }
    }

    private static string Hash(JsonNode state) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(state.ToJsonString())));

    private static JsonNode State(byte[] save)
    {
        var root = JsonNode.Parse(save)!.AsObject();
        root.Remove("saveVersion");
        foreach (var pack in root["requiredPacks"]!.AsArray()) pack!.AsObject().Remove("version");
        RemoveBindingVersions(root);
        return root;
    }

    // Trains and controllers name their definition as { packId, contributionId, version }.
    private static void RemoveBindingVersions(JsonNode? node)
    {
        if (node is JsonObject o)
        {
            if (o.ContainsKey("packId")) o.Remove("version");
            foreach (var (_, value) in o) RemoveBindingVersions(value);
        }
        else if (node is JsonArray a) foreach (var value in a) RemoveBindingVersions(value);
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Repository root not found.");
    }
}

[Trait("Category", "StateDigests")]
public class StateDigestTests
{
    private const string Save = """
        {"saveVersion":16,"requiredPacks":[{"id":"a","version":"2"}],"random":{"version":1},
        "mixed":{"cash":"5","trains":[{"definition":{"packId":"a","contributionId":"t","version":"2"}}]}}
        """;

    private static string Of(string save) => StateDigests.Of(Encoding.UTF8.GetBytes(save));

    [Fact]
    public void Format_and_pack_versions_do_not_move_a_digest_but_state_does()
    {
        Assert.Equal(Of(Save), Of(Save.Replace("\"saveVersion\":16", "\"saveVersion\":17").Replace("\"version\":\"2\"", "\"version\":\"3\"")));
        Assert.NotEqual(Of(Save), Of(Save.Replace("\"cash\":\"5\"", "\"cash\":\"6\"")));
        Assert.NotEqual(Of(Save), Of(Save.Replace("\"random\":{\"version\":1}", "\"random\":{\"version\":2}")));
        Assert.NotEqual(Of(Save), Of(Save.Replace("\"contributionId\":\"t\"", "\"contributionId\":\"u\"")));
        Assert.NotEqual(Of(Save), Of(Save.Replace("\"id\":\"a\"", "\"id\":\"b\"")));
    }
}
