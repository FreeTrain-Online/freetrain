using FreeTrain.Online.Server;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Content;

if (args.Length > 0 && args[0] == "--headless-trace")
    return HeadlessTrace.Run(args);
if (args.Length == 1 && args[0] == "--headless-profile")
    return HeadlessProfile.Run();
if (args.Length > 0 && args[0] == "--import-legacy")
    return LegacyImportCommand.Run(args);

// Explicit loopback-only historical UI regression harness. Normal service startup is canonical.
var prototypeRegression = args.Contains("--prototype-regression-harness");
var pluginArguments = PluginStartup.ParseArgumentsWithOptions(args.Where(a => a != "--prototype-regression-harness").ToArray());
var builder = WebApplication.CreateBuilder(pluginArguments.Remaining);
var configuredPlugins = builder.Configuration.GetSection("FreeTrainOnline:PluginDirectories").Get<string[]>() ?? [];
var allPluginDirs = pluginArguments.Directories.Concat(configuredPlugins.Select(Path.GetFullPath)).ToArray();
var pluginCacheDir = pluginArguments.CacheDirectory ?? builder.Configuration["FreeTrainOnline:PluginCacheDirectory"]
    ?? Path.Combine(Path.GetTempPath(), "freetrain-plugin-cache");
var optionalPlugins = await PluginStartup.Load(allPluginDirs, cacheDirectory: pluginCacheDir);
_ = FixedHeightmaps.Read(optionalPlugins); // Validate reviewed provider metadata before serving requests.
var registryHolder = new PluginRegistryHolder(optionalPlugins);
builder.Services.AddSingleton(optionalPlugins);
builder.Services.AddSingleton(registryHolder);
if (pluginArguments.WatchPlugins || builder.Environment.IsDevelopment())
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
var devScenarios = builder.Configuration.GetSection("FreeTrainOnline:DevScenarios").Get<DevScenarioOptions>() ?? new();
var checkpointOptions = builder.Configuration.GetSection("FreeTrainOnline:Saves").Get<CheckpointOptions>() ?? new();
if (checkpointOptions.Interval < TimeSpan.FromSeconds(1) || checkpointOptions.Interval > TimeSpan.FromMinutes(5))
    throw new InvalidOperationException("Checkpoint interval must be between one second and five minutes.");
builder.Services.AddSingleton(checkpointOptions);
builder.Services.AddSingleton(_ => new SaveStorage(checkpointOptions.Directory));
builder.Services.AddSingleton(networkOptions);
if (prototypeRegression && builder.Configuration["urls"]!.Split(';').Any(url => !Uri.TryCreate(url, UriKind.Absolute, out var uri) || !uri.IsLoopback))
    throw new InvalidOperationException("The prototype regression harness requires loopback binding.");
builder.Services.AddSingleton(services => DevScenarioCache.Create(devScenarios, services.GetRequiredService<ILogger<DevScenarioCache>>()));
builder.Services.AddSingleton<NetworkSession>(services => new(networkOptions, services.GetRequiredService<SaveStorage>(),
    services.GetRequiredService<ILogger<NetworkSession>>(),
    prototypeRegression ? (epoch,expiry) => SessionComposition.CreatePrototypeHost(epoch,expiry) : null, startupWorld,
    services.GetRequiredService<DevScenarioCache>()));
builder.Services.AddSingleton<SessionDriver>();
builder.Services.AddHostedService(services => services.GetRequiredService<SessionDriver>());
var app = builder.Build();
foreach (var diagnostic in rollingStock.Diagnostics)
    app.Logger.LogWarning("Rolling stock {PackId}/{ContributionId} unavailable ({Code}): {Detail}",
        diagnostic.Binding.PackId, diagnostic.Binding.ContributionId, diagnostic.Code, diagnostic.Detail);
app.UseDeployment();
app.MapGet("/health", (SessionDriver driver) => Results.Json(new { status = driver.CheckpointError == null ? "ok" : "degraded", stage = "deployment", protocolVersion = ProtocolIdentity.Version, checkpointError = driver.CheckpointError }, statusCode: driver.CheckpointError == null ? 200 : 503));
app.MapNetwork();
app.MapPluginContent();
app.Run();

return 0;
