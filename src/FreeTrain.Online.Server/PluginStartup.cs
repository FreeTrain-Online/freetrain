using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using FreeTrain.Online.Content;
using FreeTrain.Online.Content.Loader;

namespace FreeTrain.Online.Server;

/// <summary>
/// Holds the active plugin registry snapshot (bundled + optional sets) and retains previous
/// content-keyed files so in-flight browser fetches succeed across dev hot reloads.
/// </summary>
public sealed class PluginRegistryHolder
{
    private volatile OptionalPluginRegistry current;
    private readonly ConcurrentQueue<OptionalPluginRegistry> previous = new();
    private readonly ConcurrentDictionary<Guid, Channel<EnabledContent>> subscribers = new();
    private readonly ConditionalWeakTable<OptionalPluginRegistry, ConcurrentDictionary<(string Url, string Encoding), byte[]>> compressedCache = new();

    public PluginRegistryHolder(OptionalPluginRegistry initial) => current = initial;
    public OptionalPluginRegistry Current => current;

    private (OptionalPluginRegistry Owner, byte[] Data)? FindFile(string url, long maximumBytes = int.MaxValue)
    {
        var cur = current;
        if (cur.ReadFile(url, maximumBytes) is { } data) return (cur, data);
        foreach (var old in previous)
            if (old.ReadFile(url, maximumBytes) is { } oldData) return (old, oldData);
        return null;
    }

    public byte[]? ReadFile(string url, long maximumBytes = int.MaxValue) => FindFile(url, maximumBytes)?.Data;

    public byte[]? ReadFile(string url, string contentType, IEnumerable<string?> acceptEncodingHeaders, out string? contentEncoding, out bool compressible)
    {
        contentEncoding = null;
        compressible = false;
        var found = FindFile(url);
        if (found == null) return null;
        var (owner, data) = found.Value;
        compressible = data.Length >= 1024 && (
            contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) ||
            contentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase));
        if (!compressible) return data;
        var preferred = SelectEncoding(acceptEncodingHeaders);
        if (preferred == null) return data;
        var cache = compressedCache.GetOrCreateValue(owner);
        var compressed = cache.GetOrAdd((url, preferred), static (_, state) => Compress(state.Data, state.Encoding), (Data: data, Encoding: preferred));
        if (compressed.Length >= data.Length) return data;
        contentEncoding = preferred;
        return compressed;
    }

    internal static string? SelectEncoding(IEnumerable<string?> headerValues)
    {
        double? brQ = null, gzipQ = null;
        foreach (var header in headerValues)
        {
            if (string.IsNullOrWhiteSpace(header)) continue;
            foreach (var rawPart in header.Split(','))
            {
                var part = rawPart.Trim();
                if (part.Length == 0) continue;
                var segments = part.Split(';');
                var token = segments[0].Trim().ToLowerInvariant();
                if (token is not ("br" or "gzip")) continue;
                var q = 1.0;
                for (var i = 1; i < segments.Length; i++)
                {
                    var param = segments[i].Trim();
                    if (param.StartsWith("q=", StringComparison.OrdinalIgnoreCase) &&
                        double.TryParse(param[2..].Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
                    {
                        q = Math.Clamp(parsed, 0.0, 1.0);
                    }
                }
                if (token == "br") brQ = q;
                else gzipQ = q;
            }
        }
        var brOk = brQ is > 0;
        var gzipOk = gzipQ is > 0;
        if (brOk && gzipOk) return brQ >= gzipQ ? "br" : "gzip";
        if (brOk) return "br";
        if (gzipOk) return "gzip";
        return null;
    }

    private static byte[] Compress(byte[] data, string encoding)
    {
        using var output = new MemoryStream();
        if (encoding == "br")
        {
            using var brotli = new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true);
            brotli.Write(data, 0, data.Length);
        }
        else
        {
            using var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
            gzip.Write(data, 0, data.Length);
        }
        return output.ToArray();
    }

    public string? ContentType(string url)
    {
        if (current.ContentType(url) is { } ct) return ct;
        foreach (var old in previous)
            if (old.ContentType(url) is { } oct) return oct;
        return null;
    }

    public void Swap(OptionalPluginRegistry next)
    {
        var old = Interlocked.Exchange(ref current, next);
        previous.Enqueue(old);
        while (previous.Count > 4) previous.TryDequeue(out _);
        foreach (var ch in subscribers.Values)
            ch.Writer.TryWrite(next.Content);
    }

    public (Guid Id, ChannelReader<EnabledContent> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var ch = Channel.CreateBounded<EnabledContent>(new BoundedChannelOptions(4) { FullMode = BoundedChannelFullMode.DropOldest });
        subscribers[id] = ch;
        return (id, ch.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (subscribers.TryRemove(id, out var ch)) ch.Writer.TryComplete();
    }
}

/// <summary>
/// Watches loaded plugin set source directories in dev mode, rebuilds modified sets into
/// their new content-keyed cache entry on change (debounced), and atomically swaps the live registry.
/// Invalid live edits are logged and rejected without disrupting the last good pack.
/// </summary>
public sealed class PluginHotReloadService : BackgroundService
{
    private readonly PluginRegistryHolder holder;
    private readonly string[] watchedDirectories;
    private readonly string cacheDirectory;
    private readonly string? coreDirectory;
    private readonly ILogger<PluginHotReloadService> logger;

    public PluginHotReloadService(
        PluginRegistryHolder holder,
        string[] watchedDirectories,
        string cacheDirectory,
        string? coreDirectory,
        ILogger<PluginHotReloadService> logger)
    {
        this.holder = holder;
        this.watchedDirectories = watchedDirectories;
        this.cacheDirectory = cacheDirectory;
        this.coreDirectory = coreDirectory;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (watchedDirectories.Length == 0) return;
        var signal = Channel.CreateBounded<string>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        var watchers = new List<FileSystemWatcher>();
        try
        {
            foreach (var dir in watchedDirectories.Where(Directory.Exists))
            {
                var w = new FileSystemWatcher(dir)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size
                };
                void OnChange(object _, FileSystemEventArgs e)
                {
                    var ext = Path.GetExtension(e.FullPath);
                    if (ext.Equals(".xml", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".wav", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".opus", StringComparison.OrdinalIgnoreCase) ||
                        ext.Equals(".txt", StringComparison.OrdinalIgnoreCase))
                        signal.Writer.TryWrite(e.FullPath);
                }
                w.Changed += OnChange;
                w.Created += OnChange;
                w.Deleted += OnChange;
                w.Renamed += (s, e) => OnChange(s, e);
                w.EnableRaisingEvents = true;
                watchers.Add(w);
                logger.LogInformation("Watching plugin set directory for hot reload: {Directory}", dir);
            }

            await foreach (var triggerPath in signal.Reader.ReadAllAsync(stoppingToken))
            {
                // Debounce rapid multi-file saves
                await Task.Delay(250, stoppingToken);
                while (signal.Reader.TryRead(out _)) { }

                try
                {
                    var externalDirs = watchedDirectories.Where(d => !d.Equals(PluginPackCompiler.LocateBundledPluginsDirectory(), StringComparison.Ordinal)).ToArray();
                    var next = await PluginStartup.Load(externalDirs, cacheDirectory: cacheDirectory, coreDirectory: coreDirectory);
                    if (next.Content.SetHash != holder.Current.Content.SetHash ||
                        next.Content.Bundled?.ContentKey != holder.Current.Content.Bundled?.ContentKey)
                    {
                        // New and reloaded worlds use the new composition; open sessions keep theirs. A changed
                        // optional version changes the identity, so older saves take the D4 rebind path.
                        ContentProfiles.Activate(next.Profile, next.Rules);
                        holder.Swap(next);
                        logger.LogInformation("Hot-reloaded plugin content after change to {Path} (setHash={SetHash})",
                            triggerPath, next.Content.SetHash);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Plugin hot reload failed after change to {Path}; retaining previous good pack.", triggerPath);
                }
            }
        }
        finally
        {
            foreach (var w in watchers) w.Dispose();
        }
    }
}

public static class PluginStartup
{
    private sealed record ClientContentFailure(string SetHash, string? PackId, string? PluginId, string? ContributionId, string Stage, string Reason);
    private static readonly JsonSerializerOptions ClientJson = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> ClientFailureStages =
    [
        "index-fetch", "index-parse", "index-validation", "descriptor-validation", "catalog-fetch",
        "catalog-hash", "catalog-parse", "catalog-validation", "notice-validation", "music-validation"
    ];

    public static (string[] Directories, bool WatchPlugins, string? CacheDirectory, string[] Remaining) ParseArgumentsWithOptions(string[] args)
    {
        var directories = new List<string>();
        var remaining = new List<string>();
        var watch = false;
        string? cacheDir = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--plugin-dir")
            {
                if (++i == args.Length || args[i].StartsWith("--", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(args[i]))
                    throw new ArgumentException("--plugin-dir requires a plugin-set directory.");
                directories.Add(Path.GetFullPath(args[i]));
            }
            else if (args[i].StartsWith("--plugin-dir=", StringComparison.Ordinal))
            {
                var path = args[i]["--plugin-dir=".Length..];
                if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("--plugin-dir requires a directory.");
                directories.Add(Path.GetFullPath(path));
            }
            else if (args[i] == "--watch-plugins")
            {
                watch = true;
            }
            else if (args[i] == "--plugin-cache")
            {
                if (++i == args.Length || string.IsNullOrWhiteSpace(args[i]))
                    throw new ArgumentException("--plugin-cache requires a directory.");
                cacheDir = Path.GetFullPath(args[i]);
            }
            else remaining.Add(args[i]);
        }
        if (directories.Distinct(StringComparer.Ordinal).Count() != directories.Count)
            throw new ArgumentException("Duplicate --plugin-dir.");
        return (directories.ToArray(), watch, cacheDir, remaining.ToArray());
    }

    public static (string[] Directories, string[] Remaining) ParseArguments(string[] args)
    {
        var (dirs, _, _, rem) = ParseArgumentsWithOptions(args);
        return (dirs, rem);
    }

    /// <summary>
    /// Production guard: a pack's file hashes come from its own manifest, so they catch damage but not a
    /// different, complete pack. When the operator lists the expected manifest hashes
    /// (<c>sha256sum prepared-pack.json</c>; deploy/deploy.sh records them), the loaded optional packs must
    /// be exactly those. An empty list means no check. Returns whether the packs are pinned.
    /// </summary>
    public static bool RequireExpectedPacks(OptionalPluginRegistry registry, IEnumerable<string?>? expectedHashes)
    {
        var expected = (expectedHashes ?? []).Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h!.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        if (expected.Count == 0) return false;
        var packs = registry.Content.Packs;
        var unexpected = packs.Where(p => !expected.Contains(p.Hash)).Select(p => $"unexpected pack {p.Id} {p.Version} with prepared-pack.json SHA-256 {p.Hash}");
        var absent = expected.Where(h => packs.All(p => p.Hash != h)).Order(StringComparer.Ordinal).Select(h => $"no loaded pack has the expected SHA-256 {h}");
        var problems = unexpected.Concat(absent).ToArray();
        if (problems.Length > 0)
            throw new InvalidDataException($"Optional packs do not match {ExpectedPacksKey}: {string.Join("; ", problems)}. " +
                "Restore the deployed pack, or update the expected hash if this pack is intended.");
        return true;
    }

    public const string ExpectedPacksKey = "FreeTrainOnline:ExpectedPackHashes";

    public static Task<OptionalPluginRegistry> Load(
        string[] directories,
        string? preparationDirectory = null,
        string? cacheDirectory = null,
        string? coreDirectory = null)
    {
        if (directories.Length == 0) return Task.FromResult(OptionalPluginRegistry.Empty);
        var prepared = directories.Where(d => File.Exists(Path.Combine(d, "prepared-pack.json"))).ToList();
        var sources = directories.Except(prepared).ToArray();
        if (sources.Length > 0)
        {
            var resolvedCache = !string.IsNullOrWhiteSpace(cacheDirectory)
                ? Path.GetFullPath(cacheDirectory)
                : Environment.GetEnvironmentVariable("FREETRAIN_PLUGIN_CACHE")
                    ?? Path.Combine(Path.GetTempPath(), "freetrain-plugin-cache");
            var refs = new List<PreparedPackSummary> { PreparedContentCatalog.BundledPack };
            foreach (var source in sources)
            {
                try
                {
                    var summary = PluginPackCompiler.PrepareSet(source, resolvedCache, coreDirectory, referencePacks: refs);
                    prepared.Add(summary.CacheDirectory);
                    refs.Add(summary);
                }
                catch (PluginLoadException ex)
                {
                    throw new InvalidDataException("Optional plugin startup rejected the selected set(s):\n" + ex.Message, ex);
                }
            }
        }
        return Task.FromResult(OptionalPluginRegistry.Load(prepared));
    }

    public static void MapPluginContent(this WebApplication app)
    {
        var holder = app.Services.GetService<PluginRegistryHolder>()
            ?? new PluginRegistryHolder(app.Services.GetRequiredService<OptionalPluginRegistry>());
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("FreeTrain.Online.PluginContent");
        var reportedClientFailures = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

        app.MapGet("/api/content", () => Results.Json(holder.Current.Content));
        app.MapPost("/api/content/client-failure", async (HttpContext context) =>
        {
            const int maximumBytes = 2048;
            if (context.Request.ContentLength is > maximumBytes) return Results.StatusCode(413);
            try
            {
                using var body = new MemoryStream();
                var chunk = new byte[512]; int read;
                while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (body.Length + read > maximumBytes) return Results.StatusCode(413);
                    body.Write(chunk, 0, read);
                }
                var failure = JsonSerializer.Deserialize<ClientContentFailure>(body.ToArray(), ClientJson);
                var registry = holder.Current;
                var current = registry.Content;
                var pack = failure?.PackId == null ? null : current.Packs.FirstOrDefault(p => p.Id == failure.PackId);
                var indexStage = failure?.Stage is "index-fetch" or "index-parse" or "index-validation";
                if (failure == null || failure.SetHash != current.SetHash || !ClientFailureStages.Contains(failure.Stage) ||
                    string.IsNullOrWhiteSpace(failure.Reason) || failure.Reason.Length > 256 || failure.Reason.Any(char.IsControl) ||
                    (indexStage ? failure.PackId != null || failure.PluginId != null || failure.ContributionId != null : pack == null) ||
                    failure.PluginId == null && failure.ContributionId != null)
                    return Results.BadRequest();
                JsonElement plugin = default;
                if (failure.PluginId != null)
                {
                    var catalog = registry.Catalogs.FirstOrDefault(c => c.GetProperty("packId").GetString() == failure.PackId);
                    if (catalog.ValueKind != JsonValueKind.Object ||
                        (plugin = catalog.GetProperty("plugins").EnumerateArray().FirstOrDefault(p => p.GetProperty("id").GetString() == failure.PluginId)).ValueKind != JsonValueKind.Object)
                        return Results.BadRequest();
                    // A GenericStructure child has no browse row; its pack's rules hold it.
                    if (failure.ContributionId != null && !catalog.GetProperty("contributions").EnumerateArray().Any(c =>
                        c.GetProperty("id").GetString() == failure.ContributionId && c.GetProperty("pluginId").GetString() == failure.PluginId) &&
                        registry.Rules.FirstOrDefault(r => r.PackId == failure.PackId)?.FindDefinition(failure.PackId!, failure.ContributionId)?.PluginId != failure.PluginId)
                        return Results.BadRequest();
                }
                var pluginTitle = plugin.ValueKind == JsonValueKind.Object && plugin.TryGetProperty("title", out var title) &&
                    title.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(title.GetString())
                    ? title.GetString() : failure.PluginId;
                var pluginLabel = failure.PluginId == null ? "(not isolated)" : $"{pluginTitle} ({failure.PluginId})";
                var key = $"{failure.SetHash}\n{failure.PackId}\n{failure.PluginId}\n{failure.ContributionId}\n{failure.Stage}\n{failure.Reason}";
                // Reconnecting browsers report the same deterministic failure repeatedly.
                // Log each distinct diagnosis once, with a hard process-wide bound.
                if ((reportedClientFailures.Count < 64 || reportedClientFailures.ContainsKey(key)) &&
                    reportedClientFailures.TryAdd(key, 0))
                    logger.LogError("Browser rejected enabled plugin content at {Stage} for pack {PackId}, plugin {Plugin}, contribution {ContributionId} (setHash={SetHash}): {Reason}",
                        failure.Stage, failure.PackId ?? "(content index)", pluginLabel, failure.ContributionId ?? "(not isolated)", failure.SetHash, failure.Reason);
                return Results.NoContent();
            }
            catch (JsonException) { return Results.BadRequest(); }
        });
        app.MapGet("/api/content/{id}/{key}/{**path}", (HttpContext context) =>
        {
            var url = context.Request.Path.Value!;
            var type = holder.ContentType(url) ?? (Path.GetExtension(url) switch
            {
                ".png" => "image/png",
                ".json" => "application/json",
                ".opus" => "audio/ogg",
                ".wav" => "audio/wav",
                ".txt" => "text/plain; charset=utf-8",
                _ => "application/octet-stream"
            });
            var data = holder.ReadFile(url, type, context.Request.Headers.AcceptEncoding, out var contentEncoding, out var compressible);
            if (data == null) return Results.NotFound();
            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            if (compressible) context.Response.Headers.Append("Vary", "Accept-Encoding");
            if (contentEncoding != null) context.Response.Headers.ContentEncoding = contentEncoding;
            return Results.Bytes(data, type);
        });
        // Open to browsers that have not signed in, so bounded. A refused browser only misses plugin hot reload.
        var eventStreams = new SemaphoreSlim(128);
        app.MapGet("/api/content/events", async (HttpContext context) =>
        {
            if (!eventStreams.Wait(0)) { context.Response.StatusCode = 503; return; }
            // The stream never ends by itself. Without the stopping token an open browser tab holds up
            // shutdown until the container is killed, before the final checkpoint is written.
            using var ending = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, app.Lifetime.ApplicationStopping);
            var token = ending.Token;
            context.Response.Headers.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";
            var (id, reader) = holder.Subscribe();
            try
            {
                var init = JsonSerializer.Serialize(holder.Current.Content, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                await context.Response.WriteAsync($"event: content-ready\ndata: {init}\n\n", Encoding.UTF8, token);
                await context.Response.Body.FlushAsync(token);
                await foreach (var content in reader.ReadAllAsync(token))
                {
                    var payload = JsonSerializer.Serialize(content, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    await context.Response.WriteAsync($"event: content-reloaded\ndata: {payload}\n\n", Encoding.UTF8, token);
                    await context.Response.Body.FlushAsync(token);
                }
            }
            catch (OperationCanceledException) { }
            finally { holder.Unsubscribe(id); eventStreams.Release(); }
        });
    }
}
