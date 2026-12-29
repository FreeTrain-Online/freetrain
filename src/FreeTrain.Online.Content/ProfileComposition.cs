using System.Text.Json;
using System.Text.Json.Nodes;

namespace FreeTrain.Online.Content;

/// <summary>
/// Composes the browser's profile bundle: the bundled <c>profiles.json</c> with each optional pack's
/// prepared fragment appended section by section, in pack ID order. Every <c>requiredPacks</c> becomes
/// the whole set, sorted by pack ID, so the browser's world identity matches the server's composed
/// profile. Fragments list GenericStructure selectors in <c>genericStructures</c>; a browser expands
/// their children (the same rule as <c>GenericStructureExpansion</c>).
/// </summary>
public static class ProfileComposition
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="packs">Each optional pack, with its prepared fragment when it has one. A pack without a
    /// fragment (prepared before fragments existed) adds only its identity.</param>
    public static byte[] Compose(byte[] bundledProfiles, IEnumerable<(string Id, string Version, byte[]? Fragment)> packs)
    {
        var bundle = JsonNode.Parse(bundledProfiles)!.AsObject();
        var required = new List<JsonNode>();
        foreach (var pack in bundle["terrainProfile"]!["requiredPacks"]!.AsArray()) required.Add(pack!.DeepClone());
        if (bundle["genericStructures"] is not JsonArray generic)
            bundle["genericStructures"] = generic = new JsonArray();
        var manifests = new JsonArray();
        foreach (var (id, version, bytes) in packs)
        {
            required.Add(new JsonObject { ["id"] = id, ["version"] = version });
            if (bytes == null) continue;
            var fragment = JsonNode.Parse(bytes)!.AsObject();
            if (fragment["schemaVersion"]?.GetValue<int>() != 1 || fragment["packId"]?.GetValue<string>() != id ||
                fragment["version"]?.GetValue<string>() != version)
                throw new InvalidDataException("Unsupported profile fragment.");
            Append(bundle, fragment, "terrainProfile", "definitions");
            Append(bundle, fragment, "railwayProfile", "bindings");
            AppendTop(bundle, fragment, "stationaryTypes");
            AppendTop(bundle, fragment, "roadCars");
            // Absent in a fragment prepared before road accessories were supported (loader 20).
            if (fragment["roadAccessories"] != null) AppendTop(bundle, fragment, "roadAccessories");
            foreach (var part in new[] { "colorTemplates", "cars", "trains", "providers" }) Append(bundle, fragment, "fleetProfile", part);
            AppendTop(bundle, fragment, "stockCatalog");
            AppendTop(bundle, fragment, "colorSchemes");
            foreach (var part in new[] { "definitions", "bells" }) Append(bundle, fragment, "stationProfile", part);
            foreach (var part in new[] { "structures", "ground", "roads" }) Append(bundle, fragment, "cityProfile", part);
            var extensions = bundle["cityProfile"]!["roadExtensions"]!.AsArray();
            foreach (var extension in fragment["cityProfile"]!["roadExtensions"]!.AsArray())
            {
                var type = extension!["sourceType"]!.GetValue<string>();
                var target = extensions.FirstOrDefault(e => e!["sourceType"]!.GetValue<string>() == type);
                if (target == null) extensions.Add(extension.DeepClone());
                else foreach (var d in extension["definitions"]!.AsArray()) target["definitions"]!.AsArray().Add(d!.DeepClone());
            }
            foreach (var row in fragment["genericStructures"]!.AsArray()) generic.Add(row!.DeepClone());
            manifests.Add(fragment["pluginManifests"]!.DeepClone());
        }
        var sorted = required.OrderBy(p => p["id"]!.GetValue<string>(), StringComparer.Ordinal).ToArray();
        if (sorted.Select(p => p["id"]!.GetValue<string>()).Distinct(StringComparer.Ordinal).Count() != sorted.Length)
            throw new InvalidDataException("Duplicate composed pack.");
        foreach (var section in new[] { "terrainProfile", "railwayProfile", "fleetProfile", "cityProfile" })
            bundle[section]!["requiredPacks"] = new JsonArray([.. sorted.Select(p => p.DeepClone())]);
        // ExAV binds by contribution ID only: a random-land may select a static land from another pack.
        var landOwners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var g in bundle["cityProfile"]!["ground"]!.AsArray())
        {
            var r = g!["reference"]!;
            landOwners.TryAdd(r["contributionId"]!.GetValue<string>(), r["packId"]!.GetValue<string>());
        }
        foreach (var g in bundle["cityProfile"]!["ground"]!.AsArray())
        {
            if (g!["handler"]?.GetValue<string>() != "random-land") continue;
            foreach (var sel in g["selections"]!.AsArray())
            {
                var cid = sel!["contributionId"]!.GetValue<string>();
                if (landOwners.TryGetValue(cid, out var owner)) sel["packId"] = owner;
            }
        }
        bundle["packManifests"] = manifests;
        return JsonSerializer.SerializeToUtf8Bytes(bundle, Json);
    }

    private static void Append(JsonObject bundle, JsonObject fragment, string section, string part)
    {
        var target = bundle[section]![part]!.AsArray();
        foreach (var row in fragment[section]![part]!.AsArray()) target.Add(row!.DeepClone());
    }

    private static void AppendTop(JsonObject bundle, JsonObject fragment, string part)
    {
        var target = bundle[part]!.AsArray();
        foreach (var row in fragment[part]!.AsArray()) target.Add(row!.DeepClone());
    }
}
