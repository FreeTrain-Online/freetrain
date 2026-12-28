using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

// P10-08 D4 (OWNER-IMPORT-D4). A current-format save whose required packs differ from this server's
// (in practice: written before a bundled catalog revision changed its hash) is analysed, reported and,
// after the Owner confirms, loaded. Scope chosen by the owner on 17 December 2026: rebind and verify.
//  - A pack this server has under the same ID is "revised": every reference into it is checked by
//    contribution ID (and recipe ID) against the installed catalog, as ExAV matches plugin contributions
//    by ID only (Contribution+ReferenceImpl.GetRealObject). Port-defined IDs (system:, geometry:) are
//    the port's own and need no catalog entry; the load admission is the final check. A building whose
//    ID was replaced (StructureContributionAliases) is found when its converted child is installed;
//    the load binds it, so the rebound document keeps the saved ID.
//  - A pack this server lacks is "absent": every reference into it is missing.
//  - With nothing missing, the save is rebound: requiredPacks becomes the installed set and every
//    pack-pinned content binding takes the installed version and catalog hash. Nothing else changes.
//  - With anything missing, the report lists all of it and the save is not loadable. Omitting objects
//    from a current-format save (a Save 15 omission cascade) is deferred to POST-SAVES with retention.
// Mixed and terrain-only worlds qualify. Format, ruleset and content-version mismatches stay plain incompatibleSave (not a D4 case), and so
// does a save whose packs already match (its incompatibility is something else).

public enum SaveRebindStatus { Same, Revised, Absent }

public sealed record SaveRebindPack(string Id, string Version, SaveRebindStatus Status, string? InstalledVersion);

/// <summary>A contribution reference the installed content does not have: where in the document (JSON path) and how often.</summary>
public sealed record SaveRebindMissing(string PackId, string ContributionId, string? RecipeId, string Path, int Instances);

public sealed record SaveRebindCount(string Key, int Count);

public sealed class SaveRebindAnalysis
{
    public required string? FileName { get; init; }
    public required string Ruleset { get; init; }
    public required string ContentVersion { get; init; }
    public required long Bytes { get; init; }
    public required string Sha256 { get; init; }
    public required IReadOnlyList<SaveRebindPack> Packs { get; init; }
    /// <summary>Every contribution reference in the document (each placed reference counts once).</summary>
    public required int References { get; init; }
    public required IReadOnlyList<SaveRebindCount> Kept { get; init; }
    public required IReadOnlyList<SaveRebindCount> Removed { get; init; }
    public required IReadOnlyList<SaveRebindMissing> Missing { get; init; }
    /// <summary>The rebound Save 15 document; null when something is missing.</summary>
    public required byte[]? Rebound { get; init; }
    /// <summary>The load admission's refusal of <see cref="Rebound"/>, when the caller ran it.</summary>
    public string? AdmissionFailure { get; set; }
    public bool Importable => Rebound != null && AdmissionFailure == null;

    public string ToText(bool japanese = false)
    {
        string L(string en, string ja) => japanese ? ja : en;
        var n = CultureInfo.InvariantCulture;
        var b = new StringBuilder();
        b.AppendLine(L("Save with changed content — report", "コンテンツが変わったセーブ — レポート"));
        b.AppendLine();
        b.AppendLine(L("File: ", "ファイル: ") + (FileName ?? L("(server slot)", "（サーバーのスロット）")));
        b.AppendLine(L("Size: ", "サイズ: ") + Bytes.ToString("N0", n) + L(" bytes", " バイト"));
        b.AppendLine("SHA-256: " + Sha256);
        b.AppendLine(L("Save format: ", "セーブ形式: ") + SaveCodec.Version.ToString(n) + " · " + Ruleset + " · " + ContentVersion);
        b.AppendLine();
        b.AppendLine(L("Content packs", "コンテンツパック"));
        foreach (var p in Packs)
        {
            var saved = $"{p.Id} {p.Version}";
            b.AppendLine("  " + saved + ": " + p.Status switch
            {
                SaveRebindStatus.Same => L("installed", "インストール済み"),
                SaveRebindStatus.Revised => L($"revised on this server: {p.InstalledVersion}",
                    $"このサーバーでは改訂版: {p.InstalledVersion}"),
                _ => L("not installed", "インストールされていない"),
            });
        }
        b.AppendLine();
        var found = References - Missing.Sum(m => m.Instances);
        b.AppendLine(L($"Contribution references: {References.ToString("N0", n)} checked by ID, {found.ToString("N0", n)} found.",
            $"コントリビューション参照: {References.ToString("N0", n)} 件を ID で確認、{found.ToString("N0", n)} 件あり。"));
        if (Missing.Count > 0)
        {
            b.AppendLine();
            b.AppendLine(L($"Missing contributions ({Missing.Count.ToString(n)})", $"見つからないコントリビューション（{Missing.Count.ToString(n)}）"));
            foreach (var m in Missing)
                b.AppendLine($"  {m.PackId} {m.ContributionId}{(m.RecipeId is { } r && r != m.ContributionId ? " / " + r : "")}: " +
                    L($"{m.Instances.ToString("N0", n)} in {m.Path}", $"{m.Path} に {m.Instances.ToString("N0", n)} 件"));
            b.AppendLine();
            b.AppendLine(L("This save cannot be loaded: the contributions above are not installed. Loading a current-format save without them is not supported yet.",
                "このセーブは読み込めません。上記のコントリビューションがインストールされていません。現在の形式のセーブを、それらなしで読み込むことはまだできません。"));
        }
        else if (AdmissionFailure != null)
        {
            b.AppendLine();
            b.AppendLine(L("This save cannot be loaded: the revised content no longer fits it (", "このセーブは読み込めません。改訂されたコンテンツと合いません（") +
                AdmissionFailure + L(").", "）。"));
        }
        else
        {
            b.AppendLine();
            b.AppendLine(L("Every object keeps its saved placement. Revised contributions are matched by ID, as ExAV matches plugins; their new pictures and sounds apply.",
                "すべてのオブジェクトは保存された配置のままです。改訂されたコントリビューションは ExAV と同じく ID で対応付けられ、新しい画像と音が使われます。"));
        }
        return b.ToString();
    }
}

public static class SaveRebind
{
    /// <summary>Analyse a current-format save against the installed packs. Throws
    /// <see cref="InvalidDataException"/> ("incompatibleSave" or "invalidSave") when it is not a D4 case.</summary>
    /// <param name="known">Whether the installed pack has a contribution or recipe ID (catalog lookup).</param>
    public static SaveRebindAnalysis Analyse(byte[] data, string? fileName, IReadOnlyList<TerrainPack> installed,
        Func<string, string, bool> known, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length > SaveCodec.MaximumBytes) throw new InvalidDataException("saveTooLarge");
        Scan scan;
        try { scan = Scan.Run(data, cancellation); }
        catch (JsonException ex) { throw new InvalidDataException("invalidSave", ex); }
        var rules = (scan.Ruleset, scan.ContentVersion);
        if (scan.SaveVersion != SaveCodec.Version || scan.RequiredPacks is not { } packsSpan ||
            rules != (ProtocolIdentity.MixedRuleset, ProtocolIdentity.MixedContent) && rules != (TerrainProfile.Ruleset, TerrainProfile.ContentVersion))
            throw new InvalidDataException("incompatibleSave");

        var byId = installed.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var packs = scan.Packs.Select(p => byId.TryGetValue(p.Id, out var i)
            ? new SaveRebindPack(p.Id, p.Version, i.Version == p.Version ? SaveRebindStatus.Same : SaveRebindStatus.Revised, i.Version)
            : new SaveRebindPack(p.Id, p.Version, SaveRebindStatus.Absent, null)).ToArray();
        if (packs.Length != scan.Packs.Count || packs.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != packs.Length)
            throw new InvalidDataException("invalidSave");
        if (packs.All(p => p.Status == SaveRebindStatus.Same) && installed.All(i => packs.Any(p => p.Id == i.Id)))
            throw new InvalidDataException("incompatibleSave"); // the packs match: the save is incompatible for another reason
        var status = packs.ToDictionary(p => p.Id, p => p.Status, StringComparer.Ordinal);

        var kept = new Dictionary<string, int>(StringComparer.Ordinal);
        var removed = new Dictionary<string, int>(StringComparer.Ordinal);
        var missing = new Dictionary<(string, string, string?, string), int>();
        foreach (var r in scan.References)
        {
            var found = status.TryGetValue(r.PackId, out var s) ? s switch
            {
                SaveRebindStatus.Same => true,
                SaveRebindStatus.Revised => Installed(r),
                _ => false,
            } : byId.ContainsKey(r.PackId) && Installed(r);
            var family = r.Family;
            if (found) { if (family != null) kept[family] = kept.GetValueOrDefault(family) + 1; continue; }
            removed[family ?? "definitions"] = removed.GetValueOrDefault(family ?? "definitions") + 1;
            var key = (r.PackId, r.ContributionId, r.RecipeId, r.Path);
            missing[key] = missing.GetValueOrDefault(key) + 1;
        }

        byte[]? rebound = null;
        if (missing.Count == 0)
        {
            var edits = new List<(int Start, int Length, string Json)>
            {
                (packsSpan.Start, packsSpan.Length, JsonSerializer.Serialize(installed.OrderBy(p => p.Id, StringComparer.Ordinal)
                    .Select(p => new { id = p.Id, version = p.Version }))),
            };
            foreach (var binding in scan.Bindings)
                if (status.GetValueOrDefault(binding.PackId) == SaveRebindStatus.Revised || !status.ContainsKey(binding.PackId))
                {
                    var target = byId[binding.PackId];
                    edits.Add((binding.Version.Start, binding.Version.Length, JsonSerializer.Serialize(target.Version)));
                }
            rebound = Splice(data, edits);
        }
        return new()
        {
            FileName = fileName, Ruleset = scan.Ruleset!, ContentVersion = scan.ContentVersion!, Bytes = data.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(data)), Packs = packs,
            References = scan.References.Count,
            Kept = Counts(kept), Removed = Counts(removed),
            Missing = missing.Select(m => new SaveRebindMissing(m.Key.Item1, m.Key.Item2, m.Key.Item3, m.Key.Item4, m.Value))
                .OrderBy(m => m.PackId, StringComparer.Ordinal).ThenBy(m => m.ContributionId, StringComparer.Ordinal)
                .ThenBy(m => m.Path, StringComparer.Ordinal).ToArray(),
            Rebound = rebound,
        };

        bool Installed(Reference r) => Known(r.PackId, r.ContributionId) && (r.RecipeId is null || Known(r.PackId, r.RecipeId)) ||
            r.RecipeId is { } recipe && BuildingPaths.Contains(r.Path) && StructureContributionAliases.InstalledChild(
                new(r.PackId, r.ContributionId, recipe), byId.Keys, d => known(d.PackId, d.ContributionId)) is not null;
        bool Known(string pack, string id) => id.StartsWith("system:", StringComparison.Ordinal) || id.StartsWith("geometry:", StringComparison.Ordinal) || known(pack, id);
        static SaveRebindCount[] Counts(Dictionary<string, int> counts) =>
            counts.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => new SaveRebindCount(c.Key, c.Value)).ToArray();
    }

    // Where a save records a building's definition: the references the load binds to a converted child.
    private static readonly HashSet<string> BuildingPaths = ["mixed.city.structures.definition", "mixed.city.producers.initialDefinition",
        "mixed.city.plans.selected.definition", "spatial.entities.definition"];

    private static byte[] Splice(byte[] data, List<(int Start, int Length, string Json)> edits)
    {
        edits.Sort((a, b) => a.Start.CompareTo(b.Start));
        using var output = new MemoryStream(data.Length + 1024);
        var at = 0;
        foreach (var (start, length, json) in edits)
        {
            if (start < at) throw new InvalidDataException("invalidSave");
            output.Write(data, at, start - at);
            output.Write(Encoding.UTF8.GetBytes(json));
            at = start + length;
        }
        output.Write(data, at, data.Length - at);
        return output.ToArray();
    }

    private readonly record struct Span(int Start, int Length);
    private sealed record Reference(string PackId, string ContributionId, string? RecipeId, string? Family, string Path);
    private sealed record Binding(string PackId, Span Version);
    private sealed record Pack(string Id, string Version);

    // One forward pass over the document with Utf8JsonReader: no tree is built, so a save at the size cap
    // costs about its own bytes. Reference and pack objects are flat; their string members are collected
    // with their byte spans so the rebind can splice the two pinned values without re-serializing.
    private sealed class Scan
    {
        public int? SaveVersion; public string? Ruleset; public string? ContentVersion;
        public Span? RequiredPacks;
        public readonly List<Pack> Packs = [];
        public readonly List<Reference> References = [];
        public readonly List<Binding> Bindings = [];

        private sealed class Frame(bool isObject, string? name)
        {
            public readonly bool IsObject = isObject;
            public readonly string? Name = name;
            public Dictionary<string, (string Value, Span Span)>? Strings;
        }
        private static readonly HashSet<string> Members = ["id", "packId", "version", "contributionId", "recipeId"];

        public static Scan Run(byte[] data, CancellationToken cancellation)
        {
            var scan = new Scan();
            var reader = new Utf8JsonReader(data, new JsonReaderOptions { MaxDepth = 64 });
            var stack = new List<Frame>();
            string? property = null;
            var requiredStart = -1;
            long tokens = 0;
            while (reader.Read())
            {
                if ((++tokens & 0xFFFFF) == 0) cancellation.ThrowIfCancellationRequested();
                switch (reader.TokenType)
                {
                    case JsonTokenType.PropertyName:
                        property = reader.GetString();
                        break;
                    case JsonTokenType.StartObject:
                    case JsonTokenType.StartArray:
                    {
                        var parent = stack.Count > 0 ? stack[^1] : null;
                        var name = parent is { IsObject: true } ? property : null;
                        if (stack.Count == 1 && name == "requiredPacks" && reader.TokenType == JsonTokenType.StartArray)
                            requiredStart = (int)reader.TokenStartIndex;
                        stack.Add(new(reader.TokenType == JsonTokenType.StartObject, name));
                        property = null;
                        break;
                    }
                    case JsonTokenType.EndArray:
                        if (stack.Count == 2 && stack[^1].Name == "requiredPacks" && requiredStart >= 0)
                            scan.RequiredPacks = new(requiredStart, (int)reader.TokenStartIndex + 1 - requiredStart);
                        stack.RemoveAt(stack.Count - 1);
                        break;
                    case JsonTokenType.EndObject:
                        scan.Close(stack);
                        stack.RemoveAt(stack.Count - 1);
                        break;
                    case JsonTokenType.String:
                        if (stack.Count == 1)
                        {
                            if (property == "ruleset") scan.Ruleset = reader.GetString();
                            else if (property == "contentVersion") scan.ContentVersion = reader.GetString();
                        }
                        else if (stack[^1].IsObject && property != null && Members.Contains(property))
                        {
                            var frame = stack[^1];
                            frame.Strings ??= new(StringComparer.Ordinal);
                            var length = reader.HasValueSequence ? throw new JsonException() : reader.ValueSpan.Length + 2;
                            frame.Strings[property] = (reader.GetString()!, new((int)reader.TokenStartIndex, length));
                        }
                        break;
                    case JsonTokenType.Number:
                        if (stack.Count == 1 && property == "saveVersion" && reader.TryGetInt32(out var version)) scan.SaveVersion = version;
                        break;
                }
            }
            return scan;
        }

        private void Close(List<Frame> stack)
        {
            var frame = stack[^1];
            if (frame.Strings is not { } s) return;
            if (stack.Count == 3 && stack[1].Name == "requiredPacks")
            {
                if (s.TryGetValue("id", out var id) && s.TryGetValue("version", out var v))
                    Packs.Add(new(id.Value, v.Value));
                return;
            }
            if (!s.TryGetValue("packId", out var pack) || !s.TryGetValue("contributionId", out var contribution)) return;
            var chain = stack.Select(f => f.Name).Where(n => n != null).Cast<string>().ToArray();
            References.Add(new(pack.Value, contribution.Value, s.TryGetValue("recipeId", out var recipe) ? recipe.Value : null, Family(chain), string.Join('.', chain)));
            if (s.TryGetValue("version", out var version))
                Bindings.Add(new(pack.Value, version.Span));
        }

        // Families for the confirmation's counts (the keys the browser names). Geometric duplicates (spatial
        // entities, car voxels, producers, half buildings, the terrain definition table) are checked but not counted.
        private static string? Family(string[] chain)
        {
            bool Has(string name) => chain.Contains(name, StringComparer.Ordinal);
            if (Has("spatial") || Has("packedTerrain") || Has("producers") || Has("halves")) return null;
            if (Has("fleet")) return Has("cars") ? "cars" : Has("trains") ? "trains" : Has("controllers") ? "TrainController" : "fleet";
            if (Has("stationGraph")) return Has("buildings") ? "stations" : Has("platforms") ? "Bell" : "stations";
            if (Has("defaultBell")) return "Bell";
            if (Has("voxels"))
                return Has("rail") ? "track" : Has("road") ? "roads" : Has("platform") ? "platforms" : Has("accessory") ? "Accessory" : Has("car") ? null : "Voxel";
            if (Has("city")) return Has("structures") ? "structures" : Has("ground") ? "land" : Has("fences") ? "Fence" : "city";
            return chain.LastOrDefault();
        }
    }
}
