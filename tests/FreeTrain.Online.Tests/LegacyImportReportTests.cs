using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace FreeTrain.Online.Tests;

// P10-07: the import report (D3). See doc/parity/parity-legacy-import-report.md.
// FREETRAIN_LEGACY_REPORT_OUTPUT=<dir> writes every sample's EN/JA text there, for review and to refresh
// the golden files.
public sealed class LegacyImportReportTests(ITestOutputHelper output)
{
    private const string Stable = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgd";
    private const string StableSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12.ftgt";
    private const string Buildings = "tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgd";
    private const string BuildingsSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12-buildings.ftgt";
    // The owner's first real stadium (17 December): the buildings world grown further, with a bundled SoccerStadium.
    private const string Stadium = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgd";
    private const string StadiumSoap = "tests/fixtures/legacy-samples/exav-2.1.1.12-stadium.ftgt";
    private const string Golden = "tests/fixtures/legacy-samples/reports";
    // Third-party cities, untracked (doc/parity/legacy-import-samples.json); skipped when absent.
    private const string Exav04 = LegacyPortWorldTests.Exav04;
    private const string Exav062 = "tmp/チョココロネB400x600x16.ftgd";
    private const string AyasePierId = "{556E9EC4-5751-43DA-8F08-A1484E233811}";
    private const string DefaultBell = LegacyContributionResolver.DefaultBellId;

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "FreeTrain.Online.slnx"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    private static JsonElement Json(string path) => JsonDocument.Parse(File.ReadAllBytes(Path.Combine(RepositoryRoot(), path))).RootElement;
    private static JsonElement Record() => Json("doc/parity/legacy-import-report.json");

    private static IEnumerable<LegacyCatalogEntry> BundledEntries()
    {
        using var stream = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        return LegacyContributionCatalog.FromCatalog(PreparedContentCatalog.BundledPackId, JsonDocument.Parse(stream).RootElement.Clone()).ToArray();
    }

    private static readonly Lazy<LegacyContributionCatalog> baseOnly = new(() => LegacyContributionCatalog.Create(BundledEntries()));
    private static readonly Lazy<LegacyPortDefinitions> bundled = new(() => LegacyPortDefinitions.FromProfile(RailwayProfiles.Bundled));

    /// <summary>The V2 suite as an installed but disabled pack: identity only, as the resolver tests' hypothetical catalog.</summary>
    private static LegacyContributionCatalog DisabledV2()
    {
        var index = LegacyIdentityIndex.Shipped;
        var entries = new Dictionary<string, LegacyCatalogEntry>(StringComparer.Ordinal);
        foreach (var (id, _) in index.ExplicitIds("v2")) entries.TryAdd(id, new(id, "indexed", "exav-optional-v2"));
        foreach (var (parent, _, colors, sprites) in index.Generators("v2"))
            entries[parent] = new(parent, LegacyGeneratedRecipe.GenericStructureType, "exav-optional-v2", new(colors, sprites));
        return LegacyContributionCatalog.Create(entries.Values);
    }

    private static byte[] Bytes(string path) => File.ReadAllBytes(Path.Combine(RepositoryRoot(), path));

    private static LegacyImportAnalysis Analyse(string path, LegacyContributionCatalog? installed = null) =>
        LegacyImportAnalysis.Run(Bytes(path), Path.GetFileName(path), baseOnly.Value, bundled.Value, installed);

    /// <summary>A report for a crafted model (the source is the sample's).</summary>
    private static LegacyImportReport Report(string path, LegacyWorldModel model, LegacyContributionCatalog? catalog = null, LegacyContributionCatalog? installed = null)
    {
        var data = Bytes(path);
        var world = LegacyImport.Read(data, Path.GetFileName(path));
        var resolution = LegacyContributionResolver.Resolve(model, catalog ?? baseOnly.Value);
        var plan = LegacyImportCascade.Apply(model, resolution, bundled.Value);
        return LegacyImportReport.Create(LegacyReportSource.From(data, Path.GetFileName(path), world), model, resolution, plan, installed);
    }

    private IEnumerable<(string Path, LegacyImportAnalysis Analysis)> Samples()
    {
        foreach (var path in new[] { Stable, Buildings, Stadium, Exav04, Exav062 })
        {
            if (File.Exists(Path.Combine(RepositoryRoot(), path))) yield return (path, Analyse(path));
            else output.WriteLine($"skipped: sample absent: {path}");
        }
    }

    private static LegacyWorldModel With(LegacyWorldModel model, params (string Name, object? Value)[] changes)
    {
        var copy = (LegacyWorldModel)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(model, null)!;
        foreach (var (name, value) in changes) typeof(LegacyWorldModel).GetProperty(name)!.SetValue(copy, value);
        return copy;
    }

    private static IReadOnlyList<LegacyContributionReference> Rewrite(IReadOnlyList<LegacyContributionReference> refs, int holder, string slot, string id) =>
        refs.Select(r => r.HolderId == holder && r.Slot == slot ? r with { Id = id } : r).ToArray();

    private static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>The per-sample measurement the record holds.</summary>
    private static JsonObject Summary(string path, LegacyImportReport report)
    {
        JsonObject Counts(IEnumerable<LegacyReportCount> counts) => new(counts.Select(c => KeyValuePair.Create(c.Key, (JsonNode?)JsonValue.Create(c.Count))));
        var entries = report.Plugins.SelectMany(p => p.Entries).ToArray();
        return new JsonObject
        {
            ["sample"] = path,
            ["sampleSha256"] = report.Source.Sha256,
            ["profile"] = report.Profile.Name,
            ["totals"] = JsonSerializer.SerializeToNode(report.Totals),
            ["plugins"] = report.Plugins.Count,
            ["unknownPlugins"] = report.Plugins.Count(p => p.UnknownId is not null),
            ["pluginsBySuite"] = new JsonObject(report.Plugins.GroupBy(p => p.Suite ?? "unknown").OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => KeyValuePair.Create(g.Key, (JsonNode?)JsonValue.Create(g.Count())))),
            ["entries"] = new JsonObject(entries.GroupBy(e => $"{e.Outcome}/{e.Family}").OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => KeyValuePair.Create(g.Key, (JsonNode?)new JsonObject { ["ids"] = g.Sum(e => e.Ids.Count), ["instances"] = g.Sum(e => e.Instances) }))),
            ["kept"] = Counts(report.Kept),
            ["removed"] = Counts(report.Removed),
            ["dependants"] = Counts(report.Dependants),
            ["otherRemovals"] = new JsonObject(report.OtherRemovals.Select(o => KeyValuePair.Create(o.Reason.ToString(), (JsonNode?)Counts(o.Kinds)))),
            ["adjustments"] = Counts(report.Adjustments),
            ["partial"] = report.Partial,
            ["valid"] = report.Valid,
            ["digest"] = report.Digest(),
            ["textSha256"] = new JsonObject { ["en"] = Sha(report.ToText()), ["ja"] = Sha(report.ToText("ja")) },
        };
    }

    // ------------------------------------------------------------------ record and vocabulary

    [Fact]
    public void RecordAndVocabularyCoverTheContract()
    {
        var record = Record();
        var en = ReportText.For("en");
        Assert.Equal("P10-07", record.GetProperty("slice").GetString());
        Assert.Equal(LegacyImportReport.SchemaVersion, record.GetProperty("reportSchemaVersion").GetInt32());
        Assert.Equal(LegacyImportReport.SampleLocations, record.GetProperty("sampleLocations").GetInt32());
        // Every family the contract can omit or substitute has an EN/JA name, and the record lists them all.
        var contract = Json("doc/parity/legacy-import-contract.json");
        var families = contract.GetProperty("families").EnumerateArray()
            .Where(f => f.GetProperty("outcome").GetString() is "omit" or "substitute-default-bell").Select(f => f.GetProperty("id").GetString()!)
            .Append(LegacyImportReport.PopulationFamily).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(families, Named(en, "family"));
        Assert.Equal(families, record.GetProperty("families").EnumerateArray().Select(f => f.GetProperty("id").GetString()!).Order(StringComparer.Ordinal));
        foreach (var f in record.GetProperty("families").EnumerateArray())
            Assert.Equal((f.GetProperty("en").GetString()!, f.GetProperty("ja").GetString()!),
                (en["family/" + f.GetProperty("id").GetString()], ReportText.For("ja")["family/" + f.GetProperty("id").GetString()]));
        // Every object kind, adjustment, other reason and continuation limit has EN/JA text.
        Assert.Equal(Enum.GetNames<LegacyObjectKind>().Order(StringComparer.Ordinal), Named(en, "kind"));
        Assert.Equal(Enum.GetNames<LegacyAdjustmentKind>().Order(StringComparer.Ordinal), Named(en, "adjustment"));
        Assert.Equal([nameof(LegacyRemovalReason.Detached), nameof(LegacyRemovalReason.NoCompletion), nameof(LegacyRemovalReason.UnexpectedLayout), nameof(LegacyRemovalReason.UnknownPlacedType)],
            Named(en, "reason"));
        Assert.Equal(Enum.GetNames<LegacyReportOutcome>().Order(StringComparer.Ordinal), Named(en, "outcome"));
        Assert.Equal(LegacyWorldMapper.Limits.Select(l => l.Id).Order(StringComparer.Ordinal), Named(en, "limit"));
        Assert.Equal(LegacyWorldMapper.Limits.Select(l => l.Id).Order(StringComparer.Ordinal),
            record.GetProperty("continuationLimits").EnumerateArray().Select(l => l.GetProperty("id").GetString()!).Order(StringComparer.Ordinal));
        // Every embedded catalog has the same keys, all with wording.
        Assert.Superset(new HashSet<string> { "en", "ja" }, ReportText.Locales.ToHashSet());
        foreach (var t in ReportText.Locales.Select(ReportText.For))
        {
            Assert.Equal(en.Keys.Order(StringComparer.Ordinal), t.Keys.Order(StringComparer.Ordinal));
            Assert.All(t.Keys, key => Assert.False(string.IsNullOrWhiteSpace(t[key]), $"{t.Locale}: {key}"));
        }
        Assert.Equal(Enum.GetNames<LegacyReportOutcome>(), record.GetProperty("outcomes").EnumerateArray().Select(o => o.GetProperty("id").GetString()!));
    }

    private static IEnumerable<string> Named(ReportText text, string group) =>
        text.Keys.Where(k => k.StartsWith(group + "/", StringComparison.Ordinal)).Select(k => k[(group.Length + 1)..]).Order(StringComparer.Ordinal);

    [Fact]
    public void ReportLanguageFollowsTheTagItsParentsThenEnglish()
    {
        Assert.Equal("ja", ReportText.For("ja-JP").Locale);
        Assert.Equal("ja", ReportText.For("JA").Locale);
        foreach (var other in new[] { null, "", "qaa", "qaa-Latn-JP", "-", "not a tag" }) Assert.Equal("en", ReportText.For(other).Locale);
        // Each placeholder is filled once: a file name that looks like one stays as it is.
        Assert.Equal("File: {bytes} (1,234 bytes)", ReportText.For("en").Format("import/file", ("name", "{bytes}"), ("bytes", 1234)));
        Assert.Throws<InvalidOperationException>(() => ReportText.For("en").Format("import/file", ("name", "x")));
    }

    // ------------------------------------------------------------------ samples

    [Fact]
    public void SamplesMatchTheRecord()
    {
        // Every sample is measured before any is compared, so a refresh can copy all rows from the output.
        var expected = Record().GetProperty("samples").EnumerateArray().ToArray();
        var mismatches = new List<string>();
        var directory = Environment.GetEnvironmentVariable("FREETRAIN_LEGACY_REPORT_OUTPUT");
        foreach (var (path, analysis) in Samples())
        {
            var report = analysis.Report;
            var actual = Summary(path, report);
            output.WriteLine(actual.ToJsonString());
            if (directory is not null)
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, Path.GetFileName(path) + ".en.txt"), report.ToText());
                File.WriteAllText(Path.Combine(directory, Path.GetFileName(path) + ".ja.txt"), report.ToText("ja"));
            }
            var row = expected.SingleOrDefault(s => s.GetProperty("sampleSha256").GetString() == report.Source.Sha256);
            if (row.ValueKind != JsonValueKind.Object || !JsonNode.DeepEquals(JsonNode.Parse(row.GetRawText()), actual)) mismatches.Add(path);
        }
        Assert.Empty(mismatches);
    }

    [Fact]
    public void WholeImportsReportNothingMissing()
    {
        foreach (var (path, analysis) in Samples().Where(s => s.Path is Stable or Exav062))
        {
            var report = analysis.Report;
            Assert.False(report.Partial);
            Assert.True(report.Valid);
            Assert.Empty(report.Plugins);
            Assert.Empty(report.Removed);
            Assert.Empty(report.Adjustments);
            Assert.Equal(report.Totals.Ids, report.Totals.IdsImported);
            var text = report.ToText();
            Assert.Contains("Every object of the save is imported.", text);
            Assert.DoesNotContain("Plugins not imported", text);
            Assert.Contains("セーブのすべてのオブジェクトを読み込みます。", report.ToText("ja"));
            output.WriteLine($"{path}: {report.Totals.Ids} IDs, all imported");
        }
    }

    [Fact]
    public void StableBaselineMatchesGoldenReportsInBothFormats()
    {
        AssertGolden(Analyse(Stable).Report, "exav-2.1.1.12.ftgd");
        AssertGolden(Analyse(StableSoap).Report, "exav-2.1.1.12.ftgt");
    }

    /// <summary>ExAV sends trains outside where its window hides the map's top and bottom rows; the port only at
    /// the actual edge (TerrainWorld.IsTrainBorder). The Summary names track that stops in between.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    public void SummaryNamesTrackThatEndsAtExavsMapEdge(int outward)
    {
        var model = Analyse(Stable).Model;
        var space = new WorldSpace(model.Size.X, model.Size.Y, model.Size.Z);
        var step = new Heading(outward);
        var straight = model.Traffic.First(t => t.Rail is { Kind: LegacyRailKind.Single } r && r.Pattern.Directions.Order().SequenceEqual([2, 6]));
        // From the middle of the map to its actual edge, and the last voxel ExAV's trains reach.
        var z = model.Size.Z / 2;
        var row = new List<Location>();
        for (var at = space.ToLocation(new(space.HorizontalSize / 2, space.VerticalSize / 2, z)); space.ContainsHorizontal(at); at = at.Move(step)) row.Add(at);
        var old = row.FindIndex(p => TerrainWorld.IsSourceTrainBorder(space, p)) - 1;
        Assert.InRange(old, 1, row.Count - 3);
        // The inner end is not at an edge, so only the outer end can be reported.
        LegacyImportReport Track(int length) => Report(Stable, With(model, ("Traffic", row.Take(length)
            .Select((p, i) => straight with { SourceId = 1_000_000 + i, Location = new(p.X, p.Y, p.Z), Rail = straight.Rail! with { SourceId = 2_000_000 + i } }).ToArray())));

        const string notice = "Track ending at ExAV's map edge: ";
        foreach (var end in new[] { old, old + 1, row.Count - 2 })
        {
            var report = Track(end + 1);
            var at = new LegacyLocation(row[end].X, row[end].Y, row[end].Z);
            Assert.Equal(1, report.OldEdge!.Tracks);
            Assert.Equal([at], report.OldEdge.Locations);
            Assert.Contains($"{notice}1, at {at}\n", report.ToText());
            Assert.Contains($"ExAV のマップの端で終わる線路: 1（位置: {at}）", report.ToText("ja"));
        }
        // Short of ExAV's edge it turned trains back there too; at the actual edge they leave here.
        foreach (var length in new[] { old, row.Count })
        {
            var report = Track(length);
            Assert.Null(report.OldEdge);
            Assert.DoesNotContain(notice, report.ToText());
        }
    }

    private static void AssertGolden(LegacyImportReport report, string name)
    {
        Assert.Equal(File.ReadAllText(Path.Combine(RepositoryRoot(), Golden, name + ".en.txt")), report.ToText());
        Assert.Equal(File.ReadAllText(Path.Combine(RepositoryRoot(), Golden, name + ".ja.txt")), report.ToText("ja"));
    }

    [Fact]
    public void BuildingsSampleMatchesTheGoldenReport()
    {
        // The owner's real missing-plugin case: 5 V2 buildings and 2 construction sites, base-only.
        var report = Analyse(Buildings).Report;
        AssertGolden(report, "exav-2.1.1.12-buildings");
        Assert.All(report.Plugins, p => Assert.Equal("v2", p.Suite));
        var entries = report.Plugins.SelectMany(p => p.Entries).ToArray();
        Assert.All(entries, e => Assert.Equal(LegacyReportOutcome.Omitted, e.Outcome));
        Assert.Equal(5, entries.Where(e => e.Family == "commercial-structures").Sum(e => e.Instances));
        Assert.Equal(2, entries.Where(e => e.Family == "construction-sites").Sum(e => e.Instances));
        // Every omitted ID is in exactly one entry, every entry names locations, and the plugin names are the index's.
        var omitted = LegacyContributionResolver.Resolve(Analyse(Buildings).Model, baseOnly.Value).Ids.Where(i => i.Omitted > 0).Select(i => i.Id).Order(StringComparer.Ordinal);
        Assert.Equal(omitted, entries.SelectMany(e => e.Ids).Select(i => i.Id).Distinct().Order(StringComparer.Ordinal));
        Assert.All(entries, e => Assert.NotEmpty(e.Locations));
        foreach (var p in report.Plugins)
            Assert.Equal(LegacyIdentityIndex.Shipped.Name(p.Entries[0].Ids[0].Id), p.Title is null || p.Title == p.Directory ? p.Directory : $"{p.Title} ({p.Directory})");

        // The SOAP twin gives the same report apart from its source and name.
        var soap = Analyse(BuildingsSoap).Report;
        Assert.Equal(JsonSerializer.Serialize(report.Plugins), JsonSerializer.Serialize(soap.Plugins));
        Assert.Equal(JsonSerializer.Serialize(report.Totals), JsonSerializer.Serialize(soap.Totals));
        Assert.Equal(report.Removed, soap.Removed);
        Assert.Equal(report.Dependants, soap.Dependants);
    }

    [Fact]
    public void StadiumSampleMatchesTheGoldenReport()
    {
        // The owner's real stadium save, base-only: the bundled SoccerStadium is kept; only optional V2
        // buildings (8, including the hinisu baseball stadium) and construction sites (4) are omitted.
        var report = Analyse(Stadium).Report;
        AssertGolden(report, "exav-2.1.1.12-stadium");
        Assert.True(report.Valid);
        Assert.Empty(report.Unreviewed);
        Assert.All(report.Plugins, p => Assert.Equal("v2", p.Suite));
        Assert.DoesNotContain(report.Plugins, p => p.Directory?.Contains("soccerStadium", StringComparison.OrdinalIgnoreCase) == true);
        var entries = report.Plugins.SelectMany(p => p.Entries).ToArray();
        Assert.All(entries, e => Assert.Equal(LegacyReportOutcome.Omitted, e.Outcome));
        Assert.Equal(8, entries.Where(e => e.Family == "commercial-structures").Sum(e => e.Instances));
        Assert.Equal(4, entries.Where(e => e.Family == "construction-sites").Sum(e => e.Instances));
        Assert.Contains(report.Kept, k => k.Key == "structures" && k.Count == 1);

        var soap = Analyse(StadiumSoap).Report;
        Assert.Equal(JsonSerializer.Serialize(report.Plugins), JsonSerializer.Serialize(soap.Plugins));
        Assert.Equal(JsonSerializer.Serialize(report.Totals), JsonSerializer.Serialize(soap.Totals));
        Assert.Equal(report.Removed, soap.Removed);
        Assert.Equal(report.Dependants, soap.Dependants);
    }

    [LegacySampleFact(Exav04)]
    public void Exav04CityReportsEveryMissingPlugin()
    {
        var analysis = Analyse(Exav04);
        var report = analysis.Report;
        Assert.True(report.Valid);
        Assert.True(report.Partial);
        AssertGolden(report, "exav-0.4-city");
        // RESOLVE-F05: the one ID no P10-05 suite names is a pier aliased to its bundled replacement, so it is not reported.
        Assert.DoesNotContain(report.Plugins, p => p.UnknownId is not null || p.Suite == "exav-releases");
        Assert.DoesNotContain(report.Plugins.SelectMany(p => p.Entries).SelectMany(e => e.Ids), i => i.Id == AyasePierId);
        // Every omitted reference's ID is reported, and the instances are its distinct holders.
        var omitted = analysis.Resolution.Outcomes.Where(o => o.Resolution.Tier == LegacyResolutionTier.Omitted).ToArray();
        var entries = report.Plugins.SelectMany(p => p.Entries).Where(e => e.Outcome == LegacyReportOutcome.Omitted).ToArray();
        Assert.Equal(omitted.Select(o => o.Reference.Id).Distinct().Order(StringComparer.Ordinal), entries.SelectMany(e => e.Ids).Select(i => i.Id).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(omitted.Select(o => (o.Reference.Family, o.Reference.HolderId)).Distinct().Count(), entries.Sum(e => e.Instances));
        // CASCADE-F06: resolved and kept references differ.
        Assert.Equal((191, 179), (report.Totals.ResolvedReferences, report.Totals.KeptReferences));
        // The detached objects are reported apart from the plugins.
        Assert.Contains(report.OtherRemovals, o => o.Reason == LegacyRemovalReason.Detached);
        Assert.Contains(report.Adjustments, a => a.Key == nameof(LegacyAdjustmentKind.PlainTrack) && a.Count == 8);
    }

    // ------------------------------------------------------------------ crafted cases (on the stable sample)

    [Fact]
    public void SubstitutedAndIncompatibleEntries()
    {
        var m = LegacyWorldMapper.Map(LegacyImport.Read(Bytes(Stable), Path.GetFileName(Stable)));
        var p0 = m.Platforms[0];
        var p1 = m.Platforms[1];
        var station = m.Stations[0];
        // An unknown bell (substituted), an installed bell the port does not bind (substituted, not incompatible), and a
        // station whose voxels no longer fit its definition (incompatible).
        var refs = Rewrite(Rewrite(m.Contributions, p0.SourceId, "bellSound", "{BELL-UNKNOWN}"), p1.SourceId, "bellSound", "{BELL-INSTALLED}");
        var top = new LegacyLocation(station.BaseLocation.X, station.BaseLocation.Y, m.Size.Z - 1);
        var extra = new LegacyVoxelEntry(900_001, top, LegacyVoxelKind.Structure, "freetrain.world.structs.PThreeDimStructure+VoxelImpl", station.SourceId);
        var crafted = With(m, ("Contributions", refs), ("Voxels", m.Voxels.Append(extra).ToArray()));
        var catalog = LegacyContributionCatalog.Create(BundledEntries().Append(new("{BELL-INSTALLED}", "trainDepartureBell", "some-pack")));
        var report = Report(Stable, crafted, catalog);
        Assert.True(report.Valid);
        Assert.True(report.Partial);

        var bells = report.Plugins.SelectMany(p => p.Entries).Where(e => e.Family == "departure-bells").ToArray();
        Assert.All(bells, e => Assert.Equal(LegacyReportOutcome.Substituted, e.Outcome));
        Assert.Equal(["{BELL-INSTALLED}", "{BELL-UNKNOWN}"], bells.SelectMany(e => e.Ids).Select(i => i.Id).Order(StringComparer.Ordinal));
        Assert.Equal(2, report.Plugins.Count(p => p.UnknownId is not null && p.Entries.Any(e => e.Family == "departure-bells")));
        Assert.Contains(bells, e => e.Details.SequenceEqual(["installed, but the port binds no such bell"]));
        Assert.Equal(2, report.Totals.IdsSubstituted);

        var stationEntry = Assert.Single(report.Plugins.SelectMany(p => p.Entries), e => e.Outcome == LegacyReportOutcome.Incompatible);
        Assert.Equal(("stations", 1, station.Contribution), (stationEntry.Family, stationEntry.Instances, stationEntry.Ids.Single().Id));
        Assert.Equal([station.BaseLocation], stationEntry.Locations);
        Assert.Equal([PreparedContentCatalog.BundledPackId], stationEntry.PackIds);
        Assert.Contains("differs from the definition's 1×1×1", Assert.Single(stationEntry.Details));
        Assert.Equal(1, report.Totals.IdsIncompatible);
        Assert.Contains(report.Removed, c => c.Key == nameof(LegacyObjectKind.Station));
        Assert.Contains(report.Adjustments, c => c.Key == nameof(LegacyAdjustmentKind.HostCleared));

        var en = report.ToText();
        Assert.Contains("Substituted — Departure bells: 1 instance", en);
        Assert.Contains("Replaced by the default bell: ", en);
        Assert.Contains("Incompatible definition — Stations: 1 instance", en);
        Assert.Contains("Installed in: " + PreparedContentCatalog.BundledPackId, en);
        Assert.Contains("Platforms left without a station: ", en);
        var ja = report.ToText("ja");
        Assert.Contains("置き換え — 発車ベル: 1 件", ja);
        Assert.Contains("定義が非互換 — 駅: 1 件", ja);
        Assert.Contains("駅がなくなったホーム: ", ja);
    }

    [Fact]
    public void InstalledButDisabledSetIsNamed()
    {
        // The buildings sample, base-only, with the V2 suite installed but not enabled: every omitted ID names it.
        var report = Analyse(Buildings, DisabledV2()).Report;
        var ids = report.Plugins.SelectMany(p => p.Entries).SelectMany(e => e.Ids).ToArray();
        Assert.NotEmpty(ids);
        Assert.All(ids, i => Assert.Equal("exav-optional-v2", i.DisabledPackId));
        Assert.Contains("Provided by the optional set \"exav-optional-v2\", which is installed but not enabled for this world.", report.ToText());
        Assert.Contains("追加コンテンツ「exav-optional-v2」に含まれています。", report.ToText("ja"));
        // Without it, no entry names a set.
        Assert.All(Analyse(Buildings).Report.Plugins.SelectMany(p => p.Entries).SelectMany(e => e.Ids), i => Assert.Null(i.DisabledPackId));
    }

    [Fact]
    public void DroppedStateDefaultsAndSourceAreReported()
    {
        var report = Analyse(Stable).Report;
        var data = Bytes(Stable);
        Assert.Equal(("exav-2.1.1.12.ftgd", data.LongLength, Convert.ToHexStringLower(SHA256.HashData(data))),
            (report.Source.FileName, report.Source.Bytes, report.Source.Sha256));
        Assert.Equal(LegacyWorldMapper.Limits.Select(l => l.Id), report.ContinuationLimits);
        Assert.True(report.Defaults.GrowthEnabled);
        var text = report.ToText();
        Assert.Contains("SHA-256: " + report.Source.Sha256, text);
        Assert.Contains("Format: ExAV 2.1.1.12 (FreeTrain.Core 2.1.1.12), binary", text);
        Assert.Contains("Not imported (not world content)", text);
        Assert.Contains("City growth: enabled", text);
        foreach (var id in report.ContinuationLimits) Assert.Contains(id + ": ", text);
        Assert.Contains("形式: ExAV 2.1.1.12（FreeTrain.Core 2.1.1.12）、バイナリ", report.ToText("ja"));
        // A misnamed file: ExAV would pick the other formatter (IMPORT-F03); the report says so.
        var misnamed = LegacyImportAnalysis.Run(data, "renamed.ftgt", baseOnly.Value, bundled.Value).Report;
        Assert.True(misnamed.Source.FormatterFromContent);
        Assert.Contains("the file was read by its content", misnamed.ToText());
        Assert.Equal("SOAP", Analyse(StableSoap).Report.ToText().Split('\n').Single(l => l.StartsWith("Format: ", StringComparison.Ordinal)).Split(", ").Last());
    }

    [Fact]
    public void ReportsAreDeterministic()
    {
        foreach (var path in new[] { Stable, Buildings })
        {
            var a = Analyse(path).Report;
            var b = Analyse(path).Report;
            Assert.Equal(a.CanonicalBytes(), b.CanonicalBytes());
            Assert.Equal(a.ToText(), b.ToText());
            Assert.Equal(a.ToText("ja"), b.ToText("ja"));
        }
    }
}
