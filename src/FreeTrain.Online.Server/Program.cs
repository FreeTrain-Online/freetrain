using FreeTrain.Online.Server;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Content;
using FreeTrain.Online.Simulation;

if (args.Length > 0 && args[0] == "--import-legacy")
    return LegacyImportCommand.Run(args);
if (args.Length > 0 && args[0] == "--import-job")
    return ImportJobWorker.RunCommand(args);

var pluginArguments = PluginStartup.ParseArgumentsWithOptions(args);
var builder = WebApplication.CreateBuilder(pluginArguments.Remaining);
var configuredPlugins = builder.Configuration.GetSection("FreeTrainOnline:PluginDirectories").Get<string[]>() ?? [];
var allPluginDirs = pluginArguments.Directories.Concat(configuredPlugins.Select(Path.GetFullPath)).ToArray();
var pluginCacheDir = pluginArguments.CacheDirectory ?? builder.Configuration["FreeTrainOnline:PluginCacheDirectory"]
    ?? Path.Combine(Path.GetTempPath(), "freetrain-plugin-cache");
var optionalPlugins = await PluginStartup.Load(allPluginDirs, cacheDirectory: pluginCacheDir);
var pinnedPacks = PluginStartup.RequireExpectedPacks(optionalPlugins, builder.Configuration.GetSection(PluginStartup.ExpectedPacksKey).Get<string[]>());
_ = FixedHeightmaps.Read(optionalPlugins); // Validate reviewed provider metadata before serving requests.
// W1: every world on this server requires the whole enabled set. Compose it before any world opens.
ContentProfiles.Activate(optionalPlugins.Profile, optionalPlugins.Rules);
var contentDiagnostics = ContentProfiles.LastDiagnostics;
var registryHolder = new PluginRegistryHolder(optionalPlugins);
builder.Services.AddSingleton(optionalPlugins);
builder.Services.AddSingleton(registryHolder);
// Pinned packs never change while the server runs, so hot reload stays off.
if (!pinnedPacks && (pluginArguments.WatchPlugins || builder.Environment.IsDevelopment()))
{
    var watched = new[] { FreeTrain.Online.Content.Loader.PluginPackCompiler.LocateBundledPluginsDirectory() }
        .Concat(allPluginDirs).Distinct(StringComparer.Ordinal).ToArray();
    builder.Services.AddHostedService(sp => new PluginHotReloadService(
        registryHolder, watched, pluginCacheDir, null, sp.GetRequiredService<ILogger<PluginHotReloadService>>()));
}
// Validate and register prepared authoring data. WorldProfiles continues to
// select only implemented rules/content; this does not enable recipe handlers.
builder.Services.AddSingleton(PreparedContentCatalog.Bundled);
// Typed P5-03 stock handlers are registered independently of authoring metadata.
// Fleet commands/occupancy remain gated by the later fleet implementation.
var rollingStock = optionalPlugins.RollingStock;
builder.Services.AddSingleton(rollingStock);
// Loopback only unless an explicit deployment URL is configured.
if (string.IsNullOrEmpty(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://127.0.0.1:5080");
if (string.IsNullOrEmpty(builder.Configuration["FreeTrainOnline:OperatorSecret"]) &&
    builder.Configuration["urls"]!.Split(';').Any(url => !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsLoopback))
    throw new InvalidOperationException("A non-loopback binding requires FreeTrainOnline__OperatorSecret.");
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = SaveCodec.MaximumBytes);
var networkOptions = builder.Configuration.GetSection("FreeTrainOnline:Network").Get<NetworkOptions>() ?? new();
networkOptions.Validate();
var startupWorld = builder.Configuration.GetSection("FreeTrainOnline:StartupWorld").Get<StartupWorldOptions>() ?? new();
startupWorld.Validate();
var worldLimits = new WorldLimits(builder.Configuration.GetValue(WorldLimits.MapKey, WorldCreationProfile.MaxCells),
    builder.Configuration.GetValue(WorldLimits.ForestKey, WorldLimits.DefaultForestCells));
worldLimits.Validate();
var devScenarios = builder.Configuration.GetSection("FreeTrainOnline:DevScenarios").Get<DevScenarioOptions>() ?? new();
var demoBackdropsOptions = builder.Configuration.GetSection(DemoBackdropsOptions.Section).Get<DemoBackdropsOptions>() ?? new();
var checkpointOptions = builder.Configuration.GetSection("FreeTrainOnline:Saves").Get<CheckpointOptions>() ?? new();
if (checkpointOptions.Interval < TimeSpan.FromSeconds(1) || checkpointOptions.Interval > TimeSpan.FromMinutes(5))
    throw new InvalidOperationException("Checkpoint interval must be between one second and five minutes.");
if (checkpointOptions.MaximumSlots is < 1 or > 1000)
    throw new InvalidOperationException("FreeTrainOnline:Saves:MaximumSlots must be between 1 and 1000.");
builder.Services.AddSingleton(checkpointOptions);
builder.Services.AddSingleton(_ => new SaveStorage(checkpointOptions.Directory, checkpointOptions.MaximumSlots));
builder.Services.AddSingleton(networkOptions);
builder.Services.AddLegacyImports(builder.Configuration.GetSection(LegacyImportOptions.Section).Get<LegacyImportOptions>() ?? new(),
    checkpointOptions.Directory, allPluginDirs, pluginCacheDir);
builder.Services.AddSingleton(services => DevScenarioCache.Create(devScenarios, services.GetRequiredService<ILogger<DevScenarioCache>>()));
builder.Services.AddSingleton<NetworkSession>(services => new(networkOptions, services.GetRequiredService<SaveStorage>(),
    services.GetRequiredService<ILogger<NetworkSession>>(), null, startupWorld,
    services.GetRequiredService<DevScenarioCache>(), worldLimits));
builder.Services.AddSingleton(services => DemoBackdropRegistry.Load(demoBackdropsOptions, services.GetRequiredService<ILogger<DemoBackdropRegistry>>()));
builder.Services.AddSingleton<SessionDriver>();
builder.Services.AddHostedService(services => services.GetRequiredService<SessionDriver>());
// The final checkpoint is written after requests have drained. Stop waiting for a stuck request well
// within the container's stop grace period (deploy/compose.yaml), so the save still happens.
builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(10));
var app = builder.Build();
foreach (var diagnostic in contentDiagnostics)
    app.Logger.LogWarning("Optional content {PackId}/{ContributionId} left out of the {Part} profile: {Reason}",
        diagnostic.PackId, diagnostic.ContributionId, diagnostic.Part, diagnostic.Reason);
foreach (var pack in optionalPlugins.Content.Packs)
    app.Logger.LogInformation("Loaded optional pack {PackId} {Version} (prepared-pack.json SHA-256 {Hash}, {Check})",
        pack.Id, pack.Version, pack.Hash, pinnedPacks ? "expected" : "not pinned");
if (!optionalPlugins.Rules.IsEmpty)
    app.Logger.LogInformation("Composed gameplay profile from {Packs}", string.Join(", ", ContentProfiles.Active.Terrain.Packs.Select(p => $"{p.Id} {p.Version}")));
foreach (var diagnostic in rollingStock.Diagnostics)
    app.Logger.LogWarning("Rolling stock {PackId}/{ContributionId} unavailable ({Code}): {Detail}",
        diagnostic.Binding.PackId, diagnostic.Binding.ContributionId, diagnostic.Code, diagnostic.Detail);
app.UseDeployment();
app.MapGet("/health", (SessionDriver driver) => Results.Json(new { status = driver.CheckpointError == null ? "ok" : "degraded", stage = "deployment", protocolVersion = ProtocolIdentity.Version, checkpointError = driver.CheckpointError }, statusCode: driver.CheckpointError == null ? 200 : 503));
app.MapNetwork();
app.MapPluginContent();
app.MapDemoBackdrops();
app.Run();

return 0;
