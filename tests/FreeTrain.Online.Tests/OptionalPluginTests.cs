using System.IO.Compression;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FreeTrain.Online.Content;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

public class OptionalPluginTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "freetrain-optional-" + Guid.NewGuid().ToString("N"));
    public OptionalPluginTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, true);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private sealed class CaptureLoggerProvider(Action<string> capture) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(categoryName, capture);
        public void Dispose() { }
        private sealed class CaptureLogger(string category, Action<string> capture) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => capture($"{logLevel}:{category}:{formatter(state, exception)}");
        }
    }

    private string Pack(string id = "synthetic-one", string? dependency = null, string? definition = null)
    {
        var directory = Path.Combine(root, id); Directory.CreateDirectory(directory);
        var catalog = new
        {
            schemaVersion = 2, packId = id, version = "1", status = "prepared; not selected by a world profile", source = new { revision = "synthetic" },
            plugins = new[] { new { id, title = "Synthetic Plugin", dependencies = new[] { dependency ?? "system" } } },
            factories = Array.Empty<object>(),
            contributions = new[] { new { id = definition ?? id + "-picture", pluginId = id, type = "picture", status = "prepared; gameplay-unavailable" } },
            renderRecipes = new[] { new { id = definition ?? id + "-picture", pluginId = id, handler = "metadata", frames = Array.Empty<object>() } },
            pictures = Array.Empty<object>(), assets = Array.Empty<object>(), surfaceSets = new { }, masks = new { },
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(catalog, Json); File.WriteAllBytes(Path.Combine(directory, "catalog.json"), bytes);
        var notice = Encoding.UTF8.GetBytes("Original synthetic content, freely usable.\n"); File.WriteAllBytes(Path.Combine(directory, "notice.txt"), notice);
        var prefix = $"/api/content/{id}/{new string('a', 64)}/";
        var manifest = new
        {
            schemaVersion = 1, id, version = "1", sourceRevision = "synthetic", profile = "synthetic-v2", contentKey = new string('a', 64),
            dependencies = new[] { new PluginDependency(PreparedContentCatalog.BundledPackId, PreparedContentCatalog.Bundled.Version, PreparedContentCatalog.Bundled.CatalogHash) },
            credits = new PluginCredits("ja", new() { ["en"] = new("Fixture", "Original fixture"), ["ja"] = new("検証", "検証用") }),
            notices = new[] { new PluginNotice("notice.txt", prefix + "notice.txt", Hash(notice)) },
            files = new Dictionary<string, PluginFile> { ["catalog.json"] = new(Hash(bytes), bytes.Length), ["notice.txt"] = new(Hash(notice), notice.Length) },
        };
        File.WriteAllBytes(Path.Combine(directory, "prepared-pack.json"), JsonSerializer.SerializeToUtf8Bytes(manifest, Json));
        return directory;
    }

    [Fact]
    public void Repeated_directory_options_preserve_every_path_and_leave_other_server_flags()
    {
        var (directories, remaining) = PluginStartup.ParseArguments(["--urls", "http://localhost:5080", "--plugin-dir", root, "--plugin-dir=" + Path.Combine(root, "two")]);
        Assert.Equal(new[] { root, Path.Combine(root, "two") }, directories); Assert.Equal(new[] { "--urls", "http://localhost:5080" }, remaining);
        Assert.Throws<ArgumentException>(() => PluginStartup.ParseArguments(["--plugin-dir"]));
        Assert.Throws<ArgumentException>(() => PluginStartup.ParseArguments(["--plugin-dir= "]));
        Assert.Throws<ArgumentException>(() => PluginStartup.ParseArguments(["--plugin-dir", root, "--plugin-dir", root]));
    }

    [Fact]
    public void Multiple_packs_resolve_dependencies_independently_of_argument_order_and_never_expose_local_paths()
    {
        var one = Pack(); var two = Pack("synthetic-two", "synthetic-one");
        var registry = OptionalPluginRegistry.Load([two, one]);
        Assert.Equal(registry.Content.SetHash, OptionalPluginRegistry.Load([one, two]).Content.SetHash);
        Assert.Equal(2, registry.Content.Packs.Length);
        Assert.DoesNotContain(root, JsonSerializer.Serialize(registry.Content));
        Assert.True(registry.Compatible(registry.Content.SetHash)); Assert.False(registry.Compatible(null));
        Assert.False(registry.Compatible(new string('0', 64)));
        Assert.True(OptionalPluginRegistry.Empty.Compatible(null)); Assert.Empty(OptionalPluginRegistry.Empty.Content.Packs);
        var descriptor = registry.Content.Packs[0];
        Assert.Equal(descriptor.CatalogHash, Hash(registry.ReadFile(descriptor.CatalogUrl)!));
        Assert.Null(registry.ReadFile(descriptor.CatalogUrl + "/../prepared-pack.json"));
        File.WriteAllText(Path.Combine(one, "catalog.json"), "tampered");
        Assert.Throws<InvalidDataException>(() => registry.ReadFile(descriptor.CatalogUrl));
    }

    [Fact]
    public void Pinned_packs_refuse_a_complete_but_different_pack_and_a_missing_one()
    {
        static string ManifestHash(string pack) => Hash(File.ReadAllBytes(Path.Combine(pack, "prepared-pack.json")));
        var directory = Pack();
        var hash = ManifestHash(directory);
        var registry = OptionalPluginRegistry.Load([directory]);
        Assert.True(PluginStartup.RequireExpectedPacks(registry, [" " + hash.ToUpperInvariant() + " "]));
        // Unset, or an empty Compose variable: not pinned.
        Assert.False(PluginStartup.RequireExpectedPacks(registry, null));
        Assert.False(PluginStartup.RequireExpectedPacks(registry, ["", null]));

        // Same ID and version, valid by its own manifest: only the expected hash tells it apart.
        var swapped = OptionalPluginRegistry.Load([Pack(definition: "swapped-picture")]);
        Assert.Equal(registry.Content.Packs[0].Version, swapped.Content.Packs[0].Version);
        var error = Assert.Throws<InvalidDataException>(() => PluginStartup.RequireExpectedPacks(swapped, [hash]));
        Assert.Contains("unexpected pack synthetic-one 1", error.Message);
        Assert.Contains(ManifestHash(directory), error.Message);
        Assert.Contains(hash, error.Message);

        Assert.Throws<InvalidDataException>(() => PluginStartup.RequireExpectedPacks(OptionalPluginRegistry.Empty, [hash]));
        var both = OptionalPluginRegistry.Load([directory, Pack("synthetic-two")]);
        Assert.Throws<InvalidDataException>(() => PluginStartup.RequireExpectedPacks(both, [ManifestHash(directory)]));
    }

    [Fact]
    public void Optional_stock_uses_only_selected_verified_packs_and_never_leaks_into_bundled_registry()
    {
        var directory = Pack();
        var catalogPath = Path.Combine(directory, "catalog.json");
        var catalog = JsonNode.Parse(File.ReadAllBytes(catalogPath))!;
        using var source = File.OpenRead(PreparedContentCatalog.BundledPack.CatalogPath);
        var bundled = JsonNode.Parse(source)!;
        const string ft1 = "{F3604C61-D0D5-4c9c-ADD6-405610FA6250}";
        var definition = bundled["contributions"]!.AsArray().Single(d => d!["id"]!.GetValue<string>() == ft1)!.DeepClone();
        var recipe = bundled["renderRecipes"]!.AsArray().Single(d => d!["id"]!.GetValue<string>() == ft1)!.DeepClone();
        definition["id"] = "optional-train"; recipe["id"] = "optional-train";
        definition["pluginId"] = "synthetic-one"; recipe["pluginId"] = "synthetic-one";
        if (definition["declaration"] is JsonObject declObj) declObj["attributes"]!["id"] = "optional-train";
        catalog["contributions"] = new JsonArray(definition); catalog["renderRecipes"] = new JsonArray(recipe);
        var bytes = Encoding.UTF8.GetBytes(catalog.ToJsonString()); File.WriteAllBytes(catalogPath, bytes);
        var manifestPath = Path.Combine(directory, "prepared-pack.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        manifest["files"]!["catalog.json"] = JsonSerializer.SerializeToNode(new PluginFile(Hash(bytes), bytes.Length), Json);
        File.WriteAllText(manifestPath, manifest.ToJsonString());

        var optional = OptionalPluginRegistry.Load([directory]);
        var stocks = optional.RollingStock;
        Assert.Empty(stocks.Diagnostics); Assert.Equal(7, stocks.Trains.Length);
        var train = stocks.Trains.Single(t => t.Binding.ContributionId == "optional-train");
        Assert.Equal("synthetic-one", train.Binding.PackId); Assert.Equal(264, train.Create(2).NormalCapacity);
        Assert.Equal(PreparedContentCatalog.BundledPackId, train.Create(2).Cars[0].Reference.PackId);
        Assert.Same(stocks, optional.RollingStock);
        Assert.Throws<ArgumentException>(() => RollingStockCatalog.Bundled.ResolveTrain(train.Binding));
        Assert.Throws<ArgumentException>(() => stocks.ResolveTrain(train.Binding with { Version = "999" }));
        Assert.False(stocks.Matches(RollingStockCatalog.Bundled.Packs));
        Assert.Equal(6, OptionalPluginRegistry.Empty.RollingStock.Trains.Length);
        Assert.Equal(6, RollingStockCatalog.Bundled.Trains.Length);
    }

    [Theory]
    [InlineData("missing")][InlineData("cycle")][InlineData("collision")][InlineData("duplicate-pack")]
    [InlineData("hash")][InlineData("traversal")][InlineData("credits")][InlineData("base-version")]
    public void Invalid_set_never_publishes_partial_content(string mutation)
    {
        var one = Pack(dependency: mutation == "missing" ? "missing" : mutation == "cycle" ? "synthetic-two" : null);
        var two = Pack("synthetic-two", mutation == "cycle" ? "synthetic-one" : null, mutation == "collision" ? "synthetic-one-picture" : null);
        var path = Path.Combine(one, "prepared-pack.json"); var node = JsonNode.Parse(File.ReadAllBytes(path))!;
        if (mutation == "hash") File.WriteAllText(Path.Combine(one, "catalog.json"), "tampered");
        if (mutation == "traversal") node["files"]!["../outside"] = JsonSerializer.SerializeToNode(new PluginFile(new string('0', 64), 1), Json);
        if (mutation == "credits") node["credits"]!["locales"]!.AsObject().Remove("ja");
        if (mutation == "base-version") node["dependencies"]![0]!["version"] = "bad";
        File.WriteAllText(path, node.ToJsonString());
        Assert.Throws<InvalidDataException>(() => OptionalPluginRegistry.Load(mutation == "duplicate-pack" ? [one, one] : [one, two]));
        Assert.Empty(OptionalPluginRegistry.Empty.Content.Packs);
    }

    [Fact]
    public async Task Server_serves_only_selected_verified_files_and_fences_websocket_join_by_complete_set_hash()
    {
        var registry = OptionalPluginRegistry.Load([Pack()]);
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(registry); builder.Services.AddSingleton(new NetworkOptions());
        builder.Services.AddSingleton(TestWorlds.SmallStartup());
        builder.Services.AddSingleton<NetworkSession>(); builder.Services.AddHostedService<SessionDriver>();
        await using var app = builder.Build(); app.MapNetwork(); app.MapPluginContent(); await app.StartAsync();
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var http = new HttpClient(handler) { BaseAddress = new(app.Urls.Single()) };
        var bootstrap = await http.GetAsync("/api/bootstrap?protocolVersion=20&contentVersion=terrain-content-1");
        Assert.Equal(HttpStatusCode.OK, bootstrap.StatusCode);
        Assert.Equal(registry.Content.SetHash, bootstrap.Headers.GetValues("X-FreeTrain-Content-Set").Single());
        var descriptor = registry.Content.Packs.Single();
        Assert.Equal(descriptor.CatalogHash, Hash(await http.GetByteArrayAsync(descriptor.CatalogUrl)));
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(descriptor.CatalogUrl.Replace("catalog.json", "prepared-pack.json"))).StatusCode);
        const string query = "/api/session?protocolVersion=20&contentVersion=terrain-content-1";
        using var rejected = new ClientWebSocket(); rejected.Options.Cookies = handler.CookieContainer;
        var socketBase = http.BaseAddress!.ToString().Replace("http:", "ws:");
        await Assert.ThrowsAsync<WebSocketException>(() => rejected.ConnectAsync(new(new Uri(socketBase), query), CancellationToken.None));
        using var accepted = new ClientWebSocket(); accepted.Options.Cookies = handler.CookieContainer;
        await accepted.ConnectAsync(new(new Uri(socketBase), query + "&packSetHash=" + registry.Content.SetHash), CancellationToken.None);
        Assert.Equal(WebSocketState.Open, accepted.State); accepted.Abort(); await app.StopAsync();
    }

    [Fact]
    public async Task An_open_browser_event_stream_does_not_hold_up_shutdown()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(OptionalPluginRegistry.Empty);
        await using var app = builder.Build(); app.MapPluginContent(); await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new(app.Urls.Single()) };
        using var response = await http.GetAsync("/api/content/events", HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();
        Assert.True(await stream.ReadAsync(new byte[16]) > 0);
        // The host would otherwise wait out its whole shutdown timeout (30 s by default) for this request.
        await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Content_endpoint_compresses_json_with_brotli_or_gzip_and_leaves_png_uncompressed()
    {
        var registry = OptionalPluginRegistry.Empty;
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton(registry);
        await using var app = builder.Build(); app.MapPluginContent(); await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new(app.Urls.Single()) };
        var bundled = registry.Content.Bundled!;

        // Brotli preferred when both br and gzip are accepted
        using (var req = new HttpRequestMessage(HttpMethod.Get, bundled.CatalogUrl))
        {
            req.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate, br");
            using var res = await http.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal(["br"], res.Content.Headers.ContentEncoding.ToArray());
            Assert.Contains("Accept-Encoding", res.Headers.Vary);
            var wire = await res.Content.ReadAsByteArrayAsync();
            using var raw = new MemoryStream();
            using (var br = new BrotliStream(new MemoryStream(wire), CompressionMode.Decompress)) br.CopyTo(raw);
            Assert.True(wire.Length < raw.Length / 10, $"Expected >10x Brotli ratio, got {wire.Length} vs {raw.Length}");
            Assert.Equal(bundled.CatalogHash, Hash(raw.ToArray()));
        }

        // Gzip when br is rejected or absent
        using (var req = new HttpRequestMessage(HttpMethod.Get, bundled.CatalogUrl))
        {
            req.Headers.TryAddWithoutValidation("Accept-Encoding", "br;q=0, gzip");
            using var res = await http.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal(["gzip"], res.Content.Headers.ContentEncoding.ToArray());
            Assert.Contains("Accept-Encoding", res.Headers.Vary);
            var wire = await res.Content.ReadAsByteArrayAsync();
            using var raw = new MemoryStream();
            using (var gz = new GZipStream(new MemoryStream(wire), CompressionMode.Decompress)) gz.CopyTo(raw);
            Assert.True(wire.Length < raw.Length / 10, $"Expected >10x Gzip ratio, got {wire.Length} vs {raw.Length}");
            Assert.Equal(bundled.CatalogHash, Hash(raw.ToArray()));
        }

        // Identity fallback when neither br nor gzip is accepted
        using (var req = new HttpRequestMessage(HttpMethod.Get, bundled.CatalogUrl))
        {
            req.Headers.TryAddWithoutValidation("Accept-Encoding", "identity");
            using var res = await http.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Empty(res.Content.Headers.ContentEncoding);
            Assert.Contains("Accept-Encoding", res.Headers.Vary);
            Assert.Equal(bundled.CatalogHash, Hash(await res.Content.ReadAsByteArrayAsync()));
        }

        // PNG sheets are never re-compressed
        using var catalogDoc = JsonDocument.Parse(File.ReadAllBytes(PreparedContentCatalog.BundledPack.CatalogPath));
        var pngUrl = catalogDoc.RootElement.GetProperty("surfaceSets").EnumerateObject().First()
            .Value.GetProperty("spring/day").GetProperty("image").GetProperty("url").GetString()!;
        using (var req = new HttpRequestMessage(HttpMethod.Get, pngUrl))
        {
            req.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, deflate, br");
            using var res = await http.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Empty(res.Content.Headers.ContentEncoding);
            Assert.DoesNotContain("Accept-Encoding", res.Headers.Vary);
        }

        await app.StopAsync();
    }

    [Fact]
    public async Task Browser_content_failures_are_bounded_validated_and_logged_once_for_the_current_pack()
    {
        var directory = Pack();
        var catalogPath = Path.Combine(directory, "catalog.json");
        var catalog = JsonNode.Parse(File.ReadAllBytes(catalogPath))!;
        catalog["plugins"] = JsonSerializer.SerializeToNode(new[]
        {
            new { id = "music-plugin", title = "Synthetic Music", dependencies = new[] { "system" } },
            new { id = "structure-plugin", title = "Synthetic Structures", dependencies = new[] { "system" } }
        }, Json);
        catalog["contributions"] = JsonSerializer.SerializeToNode(new[]
        {
            new { id = "broken-song", pluginId = "music-plugin", type = "bgm", status = "prepared; gameplay-unavailable" },
            new { id = "broken-building", pluginId = "structure-plugin", type = "commercial", status = "prepared; gameplay-unavailable" }
        }, Json);
        catalog["renderRecipes"] = JsonSerializer.SerializeToNode(new[]
        {
            new { id = "broken-song", pluginId = "music-plugin", handler = "metadata", frames = Array.Empty<object>() },
            new { id = "broken-building", pluginId = "structure-plugin", handler = "metadata", frames = Array.Empty<object>() }
        }, Json);
        var catalogBytes = Encoding.UTF8.GetBytes(catalog.ToJsonString());
        File.WriteAllBytes(catalogPath, catalogBytes);
        var manifestPath = Path.Combine(directory, "prepared-pack.json");
        var manifest = JsonNode.Parse(File.ReadAllBytes(manifestPath))!;
        manifest["files"]!["catalog.json"] = JsonSerializer.SerializeToNode(new PluginFile(Hash(catalogBytes), catalogBytes.Length), Json);
        File.WriteAllText(manifestPath, manifest.ToJsonString());

        var registry = OptionalPluginRegistry.Load([directory]);
        var logs = new List<string>();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders(); builder.Logging.AddProvider(new CaptureLoggerProvider(logs.Add));
        builder.Services.AddSingleton(registry);
        await using var app = builder.Build(); app.MapPluginContent(); await app.StartAsync();
        using var http = new HttpClient { BaseAddress = new(app.Urls.Single()) };
        var pack = registry.Content.Packs.Single();
        var reports = new[]
        {
            new { pluginId = "music-plugin", contributionId = "broken-song", stage = "music-validation", reason = "Invalid optional music recording" },
            new { pluginId = "structure-plugin", contributionId = "broken-building", stage = "catalog-validation", reason = "Invalid render frame" }
        };
        foreach (var failure in reports)
        {
            var report = JsonSerializer.Serialize(new
            {
                setHash = registry.Content.SetHash, packId = pack.Id, failure.pluginId,
                failure.contributionId, failure.stage, failure.reason
            }, Json);
            using var response = await http.PostAsync("/api/content/client-failure", new StringContent(report, Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }
        var duplicateReport = JsonSerializer.Serialize(new
        {
            setHash = registry.Content.SetHash, packId = pack.Id, reports[0].pluginId,
            reports[0].contributionId, reports[0].stage, reports[0].reason
        }, Json);
        using var duplicate = await http.PostAsync("/api/content/client-failure", new StringContent(duplicateReport, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.NoContent, duplicate.StatusCode);
        var failures = logs.Where(line => line.Contains("Browser rejected enabled plugin content", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, failures.Length);
        var music = Assert.Single(failures, line => line.Contains("broken-song", StringComparison.Ordinal));
        Assert.Contains("Error:FreeTrain.Online.PluginContent:", music); Assert.Contains("music-validation", music);
        Assert.Contains("Synthetic Music (music-plugin)", music);
        var structure = Assert.Single(failures, line => line.Contains("broken-building", StringComparison.Ordinal));
        Assert.Contains("Error:FreeTrain.Online.PluginContent:", structure); Assert.Contains("catalog-validation", structure);
        Assert.Contains("Synthetic Structures (structure-plugin)", structure);
        Assert.All(failures, line => Assert.Contains(pack.Id, line));

        var stale = JsonSerializer.Serialize(new { setHash = new string('0', 64), packId = pack.Id, stage = "music-validation", reason = "stale" }, Json);
        using var rejected = await http.PostAsync("/api/content/client-failure", new StringContent(stale, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        await app.StopAsync();
    }
}
