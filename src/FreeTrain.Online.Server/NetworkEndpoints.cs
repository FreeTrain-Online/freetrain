using System.Diagnostics;
using FreeTrain.Online.Simulation;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Content;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Persistence.Legacy;
using FreeTrain.Online.Session;

namespace FreeTrain.Online.Server;

public static class NetworkEndpoints
{
    private static readonly SemaphoreSlim stateWriters = new(2);
    private const string CookieName = "freetrain-online.operator";
    public const int MaximumMessageBytes = 16384;
    public static void MapNetwork(this WebApplication app)
    {
        var saveInputs = new SemaphoreSlim(2);
        var session = app.Services.GetRequiredService<NetworkSession>();
        app.Lifetime.ApplicationStopping.Register(session.PrepareShutdown);
        var secret = app.Configuration["FreeTrainOnline:OperatorSecret"];
        if (string.IsNullOrEmpty(secret)) secret = null;
        var configured = app.Configuration.GetSection("FreeTrainOnline:Participants").Get<ParticipantAccess[]>() ?? [];
        if (configured.Length > 32 || configured.Any(p => string.IsNullOrWhiteSpace(p.Id) || p.Id.Length > 64 ||
            p.Id.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') || p.Id == "operator-1" ||
            string.IsNullOrWhiteSpace(p.Secret) || !Enum.TryParse<ParticipantRole>(p.Role, true, out var role) || !Enum.IsDefined(role)) ||
            configured.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != configured.Length ||
            configured.Select(p => p.Secret).Append(secret ?? "").Distinct(StringComparer.Ordinal).Count() != configured.Length + 1)
            throw new InvalidOperationException("Invalid FreeTrainOnline:Participants credentials.");
        // The keys in deploy/*.example are public.
        if (configured.Select(p => p.Secret).Append(secret ?? "").Any(key => key.StartsWith("replace-with-", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("An access key is still the example value. Replace it with a random one, e.g. from: openssl rand -hex 32");
        // Sign-in attempts are limited per client address, so one stranger cannot lock every player out.
        // Behind the configured proxy the address is the forwarded one (Deployment.UseDeployment).
        var accessAttempts = PartitionedRateLimiter.Create<HttpContext, string>(context => RateLimitPartition.GetFixedWindowLimiter(
            AccessClient(context.Connection.RemoteIpAddress), _ => new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
        app.Lifetime.ApplicationStopped.Register(accessAttempts.Dispose);
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(5), KeepAliveTimeout = TimeSpan.FromSeconds(10) });
        app.Use(async (context, next) =>
        {
            if (!context.Request.Path.StartsWithSegments("/api")) { await next(context); return; }
            context.Response.Headers.CacheControl = "no-store";
            if (!Permitted(context, app.Configuration, secret)) { context.Response.StatusCode = 403; return; }
            await next(context);
        });
        CookieOptions AccessCookieOptions(HttpContext context) => new()
        { HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = context.Request.IsHttps, Path = "/api", MaxAge = TimeSpan.FromHours(8) };
        bool Cookie(HttpContext context, ParticipantContext participant)
        {
            var credential = session.IssueAccess(participant);
            if (credential == null) return false;
            session.RevokeAccess(context.Request.Cookies[CookieName]);
            context.Response.Cookies.Append(CookieName, credential, AccessCookieOptions(context));
            return true;
        }
        ParticipantContext? Identity(HttpContext context) => session.ResolveAccess(context.Request.Cookies[CookieName]);
        bool Authorized(HttpContext context) => Identity(context) != null;
        var plugins = app.Services.GetService<OptionalPluginRegistry>() ?? OptionalPluginRegistry.Empty;
        bool Compatible(HttpContext context) => context.Request.Query["protocolVersion"] == ProtocolIdentity.Version.ToString() && context.Request.Query["contentVersion"].Contains(session.ContentVersion) &&
            (context.Request.Path == "/api/bootstrap" || plugins.Compatible(context.Request.Query["packSetHash"]));
        app.MapPost("/api/access", async (HttpContext context) =>
        {
            using (var attempt = accessAttempts.AttemptAcquire(context))
                if (!attempt.IsAcquired) { context.Response.StatusCode = 429; return; }
            if (context.Request.ContentLength is > MaximumMessageBytes) { context.Response.StatusCode = 413; return; }
            try
            {
                using var body = new MemoryStream(); var chunk = new byte[1024]; int read;
                while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (body.Length + read > MaximumMessageBytes) { context.Response.StatusCode = 413; return; }
                    body.Write(chunk, 0, read);
                }
                var login = JsonSerializer.Deserialize<AccessRequest>(body.ToArray(), NetworkSession.Json);
                if (login == null) { context.Response.StatusCode = 401; return; }
                ParticipantContext? participant = Equal(login.Secret, secret) ? new("operator-1")
                    : secret == null && login.Secret.Length == 0 ? new("local-" + Guid.NewGuid().ToString("N")) : null;
                foreach (var access in configured)
                    if (Equal(login.Secret, access.Secret)) participant = new(access.Id, Enum.Parse<ParticipantRole>(access.Role, true));
                if (participant == null) { context.Response.StatusCode = 401; return; }
                context.Response.StatusCode = Cookie(context, participant) ? 204 : 503;
            }
            catch (JsonException) { context.Response.StatusCode = 400; }
        });
        app.MapPost("/api/leave", (HttpContext context) =>
        {
            session.RevokeAccess(context.Request.Cookies[CookieName]);
            // A non-credential cookie prevents anonymous bootstrap from auto-joining
            // immediately after leaving, including after a browser refresh.
            context.Response.Cookies.Append(CookieName, "signed-out", AccessCookieOptions(context));
            return Results.NoContent();
        });
        app.MapGet("/api/bootstrap", (HttpContext context) =>
        {
            context.Response.Headers["X-FreeTrain-Content-Set"] = plugins.Content.SetHash;
            if (!Compatible(context)) return Results.Json(new { code = "incompatible", protocolVersion = ProtocolIdentity.Version, contentVersion = session.ContentVersion }, statusCode: 426);
            var participant = Identity(context);
            if (participant == null)
            {
                if (secret != null || context.Request.Cookies.ContainsKey(CookieName))
                    return Results.Json(new { code = "accessRequired", anonymousAccess = secret == null }, statusCode: 401);
                participant = new("local-" + Guid.NewGuid().ToString("N"));
                if (!Cookie(context, participant)) return Results.StatusCode(503); // Independent loopback identities.
            }
            var join = session.Bootstrap(participant);
            WireMessage response = context.Request.Query["metadataOnly"] == "true" || join.Snapshot.Terrain?.Cells.Length > 4096
                ? new SessionOfferMessage(join.ProtocolVersion, join.ContentVersion, join.ServerIncarnation, join.SessionId,
                    join.ParticipantId, join.Role, join.WorldEpoch, join.Ruleset, join.RequiredPacks) : join;
            return Results.Json<WireMessage>(response, NetworkSession.Json);
        });
        // Observers may query geometry; this takes one coherent read and never queues a mutation.
        app.MapPost("/api/spatial/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            if (context.Request.ContentLength is > MaximumMessageBytes) return Results.StatusCode(413);
            try
            {
                using var buffer = new MemoryStream();
                var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk, 0, count);
                }
                var query = JsonSerializer.Deserialize<SpatialQuery>(buffer.ToArray(), NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewSpatial(query), NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException)
            { return Results.Json(new { code = "staleEpoch" }, statusCode: 409); }
        });
        app.MapPost("/api/terrain/corner/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<CornerTerrainQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewCorner(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/removal/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<RemovalQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewRemoval(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/fleet/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<FleetTradeQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewFleetTrade(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/fleet/deployment/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<FleetDeploymentQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewFleetDeployment(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/city/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<CityQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewCity(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/economy/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<EconomyQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewEconomy(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/economy/accounts", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<AccountReportQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.AccountReport(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/economy/account-history", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<AccountReportQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.AccountHistoryReport(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/economy/subsidiary-market", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<AccountReportQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.SubsidiaryMarketReport(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/economy/balance-sheet", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<AccountReportQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.BalanceSheetReport(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/land/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<LandQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewLand(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/land/values", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<LandValueMapQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.LandValueMap(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex is CityConsumerUnavailableException ? "operationUnavailable" : ex.Message },statusCode:409); }
        });
        app.MapPost("/api/city/fixed/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<FixedCityQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewFixedCity(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/station/building/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<StationBuildingQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewStationBuilding(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/station/passage/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<PassageQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewPassage(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/station/platform/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<ThinPlatformQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewThinPlatform(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/station/wide-platform/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<WidePlatformQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewWidePlatform(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/station/platform/properties", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<PlatformPropertiesQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PlatformProperties(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/station/information", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<StationInformationQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.StationInformation(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/railway/signal", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<SignalStatusQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.SignalStatus(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/railway/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<RailwayQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewRailway(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        app.MapPost("/api/railway/slope/preview", async Task<IResult> (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            if (!Compatible(context)) return Results.StatusCode(426);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk,0,count);
                }
                var query = JsonSerializer.Deserialize<SlopeQuery>(buffer.ToArray(),NetworkSession.Json);
                if (query == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(session.PreviewSlope(query),NetworkSession.Json);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException)
            { return Results.BadRequest(new { code = ex is MoneyLimitException ? "moneyLimit" : "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message },statusCode:409); }
        });
        static IResult OverLimit(WorldLimitException ex) => Results.Json(new { code = ex.Message }, statusCode: 413);
        async Task<IResult> CreationOperation<T>(HttpContext context, Func<T, ParticipantContext, Task<object>> action)
        {
            var participant = Identity(context);
            if (participant == null) return Results.Unauthorized();
            if (participant.Role != ParticipantRole.Owner) return Results.StatusCode(403);
            try
            {
                using var buffer = new MemoryStream(); var chunk = new byte[1024]; int count;
                while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
                {
                    if (buffer.Length + count > MaximumMessageBytes) return Results.StatusCode(413);
                    buffer.Write(chunk, 0, count);
                }
                var input = JsonSerializer.Deserialize<T>(buffer.ToArray(), NetworkSession.Json);
                if (input == null) return Results.BadRequest(new { code = "invalidInput" });
                return Results.Json(await action(input, participant), NetworkSession.Json);
            }
            catch (UnauthorizedAccessException) { return Results.StatusCode(403); }
            catch (WorldLimitException ex) { return OverLimit(ex); }
            catch (GeographyException ex) { return Results.BadRequest(new { code = "geographyImpossible", constraint = ex.Constraint }); }
            catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidDataException or OverflowException)
            { return Results.BadRequest(new { code = "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message is "staleEpoch" or "staleRevision" or "creationBusy" or NetworkSession.WorldLoadingCode ? ex.Message : "staleCandidate" }, statusCode: 409); }
            catch (OperationCanceledException) { return Results.Json(new { code = "creationFailed" }, statusCode: 408); }
        }
        app.MapPost("/api/worlds/empty/preview", async Task<IResult> (HttpContext context) => await CreationOperation<EmptyPreviewRequest>(context,
            async (input, participant) => await session.PreviewEmpty(input, participant, context.RequestAborted)));
        app.MapPost("/api/worlds/empty/commit", async Task<IResult> (HttpContext context) => await CreationOperation<EmptyCommitRequest>(context,
            async (input, participant) => { await session.CommitEmpty(input, participant); return new { status = "confirmed" }; }));
        app.MapPost("/api/worlds/empty/cancel", async Task<IResult> (HttpContext context) => await CreationOperation<Guid>(context,
            async (input, participant) => { await session.CancelEmpty(input, participant); return new { status = "cancelled" }; }));
        app.MapPost("/api/worlds/generated/preview", async Task<IResult> (HttpContext context) => await CreationOperation<GeneratedPreviewRequest>(context,
            async (input, participant) => await session.PreviewGenerated(input, participant, context.RequestAborted)));
        app.MapGet("/api/worlds/limits", () => Results.Json(new { maximumCells = session.Limits.MaximumMapCells, maximumForestCells = session.Limits.MaximumForestCells }, NetworkSession.Json));
        app.MapGet("/api/worlds/heightmap/providers", () => Results.Json(FixedHeightmaps.Read(plugins), NetworkSession.Json));
        app.MapGet("/api/worlds/generated/forests", () => Results.Json(WorldCreationCapabilities.ForestChoices(), NetworkSession.Json));
        app.MapPost("/api/worlds/heightmap/preview", async Task<IResult> (HttpContext context) =>
        {
            var identity = Identity(context);
            if (identity == null) return Results.Unauthorized();
            if (identity.Role != ParticipantRole.Owner) return Results.StatusCode(403);
            try
            {
                using var lease = await session.ReserveCreationWorker(identity);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
                deadline.CancelAfter(TimeSpan.FromSeconds(WorldCreationJob.WorkerDeadlineSeconds));
                var query = context.Request.Query;
                if (!int.TryParse(query["h"], out var h) || !int.TryParse(query["v"], out var v) || !int.TryParse(query["z"], out var z) ||
                    !int.TryParse(query["water"], out var water) || !long.TryParse(query["epoch"], out var epoch) || !long.TryParse(query["revision"], out var revision))
                    return Results.BadRequest(new { code = "invalidInput" });
                var options = new HeightmapPreviewOptions(query["name"].ToString(), new(h, v, z), water, epoch, revision,
                    query.ContainsKey("provider") ? query["provider"].ToString() : null, query["author"].ToString());
                if (!WorldCreationProfile.Validate(new EmptyWorldRequest(WorldCreationProfile.Id, options.Name, options.Dimensions, water)).IsEmpty)
                    return Results.BadRequest(new { code = "invalidInput" });
                session.Limits.Require(options.Dimensions); // Before the image is read.
                byte[] bytes;
                string? mediaType = context.Request.ContentType is "application/octet-stream" ? null : context.Request.ContentType;
                if (options.Provider != null)
                {
                    var map = FixedHeightmaps.Read(plugins).SingleOrDefault(m => m.Binding.ContributionId == options.Provider);
                    if (map == null || map.Bytes > WorldCreationProfile.MaxImageBytes) return Results.BadRequest(new { code = "invalidInput" });
                    bytes = plugins.ReadFile(map.ImageUrl, WorldCreationProfile.MaxImageBytes) ?? throw new ArgumentException(); mediaType = null;
                }
                else
                {
                    if (context.Request.ContentLength is > WorldCreationProfile.MaxImageBytes) return Results.Json(new { code = "image-bytes" }, statusCode: 413);
                    using var buffer = new MemoryStream(); var chunk = new byte[8192]; int count;
                    while ((count = await context.Request.Body.ReadAsync(chunk, deadline.Token)) > 0)
                    {
                        if (buffer.Length + count > WorldCreationProfile.MaxImageBytes) return Results.Json(new { code = "image-bytes" }, statusCode: 413);
                        buffer.Write(chunk, 0, count);
                    }
                    bytes = buffer.ToArray();
                }
                return Results.Json(await session.PreviewHeightmap(options, bytes, mediaType, plugins, identity, lease, deadline.Token), NetworkSession.Json);
            }
            catch (WorldLimitException ex) { return OverLimit(ex); }
            catch (HeightmapException ex) { return Results.BadRequest(new { code = ex.Code }); }
            catch (UnauthorizedAccessException) { return Results.StatusCode(403); }
            catch (Exception ex) when (ex is ArgumentException or InvalidDataException or OverflowException)
            { return Results.BadRequest(new { code = "invalidInput" }); }
            catch (InvalidOperationException ex)
            { return Results.Json(new { code = ex.Message is "creationBusy" or "staleEpoch" or "staleRevision" or NetworkSession.WorldLoadingCode ? ex.Message : "staleCandidate" }, statusCode: 409); }
            catch (OperationCanceledException) { return Results.Json(new { code = "creationFailed" }, statusCode: 408); }
        });
        // Save HTTP requests use the same trusted owner credential and host FIFO as socket commands.
        app.MapGet("/api/saves", (HttpContext context) => Identity(context) is { } participant
            ? Results.Ok(session.SaveSlots(participant.Role == ParticipantRole.Owner)) : Results.Unauthorized());
        app.MapGet("/api/saves/status", (HttpContext context) => Authorized(context)
            ? Results.Ok(new { savingAvailable = session.SavingAvailable, loadingAvailable = session.SavingAvailable, startupError = session.StartupSaveError,
                maximumSlots = session.MaximumSaveSlots,
                legacyImportBytes = app.Services.GetService<ImportJobs>()?.Options.MaximumBytes ?? 0 }) : Results.Unauthorized());
        app.MapGet("/api/saves/download", async (HttpContext context) =>
        {
            if (!Authorized(context)) return Results.Unauthorized();
            try { return Results.File(await session.CaptureSave(participant: Identity(context)), "application/json", "freetrain-online-save.json"); }
            catch (InvalidDataException) { return Results.Json(new { code = "savingUnavailable" }, statusCode: 409); }
            catch (UnauthorizedAccessException) { return Results.StatusCode(403); }
            catch (InvalidOperationException ex) when (ex.Message == NetworkSession.WorldLoadingCode) { return Results.Json(new { code = ex.Message }, statusCode: 409); }
            catch (InvalidOperationException) { return Results.Json(new { code = "queueFull" }, statusCode: 503); }
        });
        // A stored save exactly as written, so also one this server cannot load. Owner only, like the previews in the list.
        app.MapGet("/api/saves/{id}/download", (HttpContext context, string id) =>
        {
            if (Identity(context) is not { } participant) return Results.Unauthorized();
            if (participant.Role != ParticipantRole.Owner) return Results.StatusCode(403);
            try { return Results.File(session.ReadSlot(id), "application/json", $"freetrain-online-{id}.json"); }
            catch (InvalidDataException ex)
            { return ex.Message == "saveTooLarge" ? Results.Json(new { code = ex.Message }, statusCode: 413) : Results.BadRequest(new { code = "invalidSave", detail = ImportProgress.Reason(ex) }); }
            catch (FileNotFoundException) { return Results.NotFound(new { code = "missingSave" }); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
            { return Results.Json(new { code = "saveFailed" }, statusCode: 503); }
        });
        async Task<IResult> SaveOperation(HttpContext context, Func<long, ParticipantContext, Task> action)
        {
            var participant = Identity(context);
            if (participant == null) return Results.Unauthorized();
            if (participant.Role != ParticipantRole.Owner) return Results.StatusCode(403);
            if (!long.TryParse(context.Request.Query["expectedWorldEpoch"], out var epoch) || epoch < 0)
                return Results.BadRequest(new { code = "invalidInput" });
            try { await action(epoch, participant); return Results.Ok(new { status = "confirmed" }); }
            catch (WorldLimitException ex) { return OverLimit(ex); }
            catch (InvalidDataException ex)
            {
                var code = ex.Message is "saveTooLarge" or "incompatibleSave" or "savingUnavailable" ? ex.Message : "invalidSave";
                return Results.Json(new { code, detail = code == "invalidSave" ? ImportProgress.Reason(ex) : null }, statusCode: code == "saveTooLarge" ? 413 : code == "savingUnavailable" ? 409 : 400);
            }
            catch (FileNotFoundException) { return Results.NotFound(new { code = "missingSave" }); }
            catch (InvalidOperationException ex) { return Results.Json(new { code = ex.Message is "staleEpoch" or "slotLimit" or NetworkSession.WorldLoadingCode ? ex.Message : "queueFull" }, statusCode: 409); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { return Results.Json(new { code = "saveFailed" }, statusCode: 503); }
            catch (OutOfMemoryException ex)
            {
                app.Logger.LogError(ex, "A save operation ran out of memory.");
                return Results.Json(new { code = NetworkSession.OutOfMemoryCode }, statusCode: 503);
            }
        }
        app.MapPost("/api/saves/validate", async Task<IResult> (HttpContext context) => await SaveOperation(context, async (epoch, participant) =>
        {
            if (!await saveInputs.WaitAsync(0)) throw new InvalidOperationException("queueFull");
            try
            {
                var save = await ImportBody(context, SaveCodec.MaximumBytes);
                if (session.Bootstrap().WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch");
                await session.ValidateSave(save, epoch, participant);
            }
            finally { saveInputs.Release(); }
        }));
        app.MapPost("/api/saves/upload", async Task<IResult> (HttpContext context) => await SaveOperation(context, async (epoch, participant) =>
        {
            if (!await saveInputs.WaitAsync(0)) throw new InvalidOperationException("queueFull");
            try
            {
                await session.LoadSave(await ImportBody(context, SaveCodec.MaximumBytes), epoch, participant);
            }
            finally { saveInputs.Release(); }
        }));
        // The confirmation request repeats the source bytes and their analysis digest. This keeps the
        // dry run independent of the live world and prevents a stale or different file being applied.
        // P10-08/09: with ?progress=1 the work streams its phases (ImportProgress); closing the request
        // cancels it, up to the point where the final load hands the world to the host.
        async Task<byte[]> ImportBody(HttpContext context, int maximum)
        {
            if (context.Request.ContentLength > maximum) throw new InvalidDataException("saveTooLarge");
            using var buffer = new MemoryStream();
            var chunk = new byte[81920]; int count;
            while ((count = await context.Request.Body.ReadAsync(chunk, context.RequestAborted)) > 0)
            {
                if (buffer.Length + count > maximum) throw new InvalidDataException("saveTooLarge");
                buffer.Write(chunk, 0, count);
            }
            return buffer.ToArray();
        }
        async Task<IResult> ImportOperation(HttpContext context, bool confirm, string[] phases,
            Func<byte[], long, ParticipantContext, ImportProgress, CancellationToken, Task<object>> work, Func<HttpContext, Task<byte[]>> input)
        {
            var participant = Identity(context);
            if (participant == null) return Results.Unauthorized();
            if (participant.Role != ParticipantRole.Owner) return Results.StatusCode(403);
            if (!long.TryParse(context.Request.Query["expectedWorldEpoch"], out var epoch) || epoch < 0)
                return Results.BadRequest(new { code = "invalidInput" });
            if (!await saveInputs.WaitAsync(0)) return Results.Json(new { code = "queueFull" }, statusCode: 409);
            try
            {
                if (session.WorldEpoch != epoch) return Results.Json(new { code = "staleEpoch" }, statusCode: 409);
                byte[] bytes;
                try { bytes = await input(context); }
                catch (InvalidDataException ex) when (ex.Message == "saveTooLarge") { return Results.Json(new { code = "saveTooLarge" }, statusCode: 413); }
                catch (FileNotFoundException) { return Results.NotFound(new { code = "missingSave" }); }
                catch (Exception ex) when (ex is InvalidOperationException or IOException) { return Results.Json(new { code = "saveFailed" }, statusCode: 503); }
                if (confirm && context.Request.Query["digest"] != Convert.ToHexStringLower(SHA256.HashData(bytes)))
                    return Results.Json(new { code = "staleCandidate" }, statusCode: 409);
                var progress = new ImportProgress(context, phases);
                await progress.Start();
                try
                {
                    var running = work(bytes, epoch, participant, progress, context.RequestAborted);
                    bytes = []; // Only the work decides how long the save is kept.
                    return await progress.Finish(await running);
                }
                catch (Exception ex) when (ImportProgress.Failure(ex) is { } failure)
                {
                    if (ex is OutOfMemoryException) app.Logger.LogError(ex, "Loading a save with changed content ran out of memory.");
                    return await progress.Finish(failure.Body, failure.Status);
                }
            }
            finally { saveInputs.Release(); }
        }
        // P10-08 D4 (OWNER-IMPORT-D4, rebind + verify): a current-format save, uploaded or in a server slot
        // (?slot=), whose packs differ from this server's. Analysis reports every reference checked by ID and
        // runs the load admission as a dry run; confirmation loads the rebound bytes. Not a D4 case (format,
        // ruleset, or matching packs): 400 incompatibleSave, as the plain load answers.
        async Task<byte[]> PartialInput(HttpContext context) => context.Request.Query["slot"] is { Count: 1 } slot
            ? session.ReadSlot(slot.ToString()) : await ImportBody(context, SaveCodec.MaximumBytes);
        // D4 checks references against every enabled pack (W1: a save needing an absent pack lands here).
        // Not inline in Partial, which could then not let go of the bytes (NetworkSession.PrepareAsync).
        Task<SaveRebindAnalysis> Analyse(byte[] bytes, string? fileName, CancellationToken token) =>
            Task.Run(() => SaveRebind.Analyse(bytes, fileName, RailwayProfiles.Active.Terrain.Packs, ContentProfiles.Knows, token), token);
        async Task<object> Partial(HttpContext context, bool confirm, byte[] bytes, long epoch, ParticipantContext participant, ImportProgress progress, CancellationToken token)
        {
            progress.Report("scan");
            session.Limits.RequireSave(bytes);
            var fileName = context.Request.Query["slot"].Count == 1 ? null : context.Request.Query["fileName"].ToString();
            var analysis = await Analyse(bytes, fileName, token);
            var locale = context.Request.Query["locale"].ToString();
            if (!confirm)
            {
                if (analysis.Rebound is { } candidate)
                {
                    progress.Report("verify");
                    try { await session.ValidateSave(candidate, epoch, participant, token); }
                    catch (InvalidDataException ex) when (ex.Message is "incompatibleSave" or "invalidSave" or "saveTooLarge")
                    { analysis.AdmissionFailure = ex.Message + (ex.InnerException is { } inner ? ": " + inner.Message : ""); }
                }
                return new { text = analysis.ToText(locale), digest = analysis.Sha256, kept = analysis.Kept, removed = analysis.Removed,
                    epoch, importable = analysis.Importable, packs = analysis.Packs, missing = analysis.Missing };
            }
            if (analysis.Rebound is not { } rebound) throw new InvalidDataException("incompatibleSave");
            var text = analysis.ToText(locale);
            var load = session.LoadSave(rebound, epoch, participant, token, progress.Report);
            bytes = []; rebound = null; analysis = null; // A failed load needs their memory for the city.
            await load;
            return new { status = "confirmed", text };
        }
        app.MapPost("/api/saves/partial/analyse", async Task<IResult> (HttpContext context) => await ImportOperation(context, false,
            ImportProgress.PartialAnalyse, (b, e, p, r, t) => Partial(context, false, b, e, p, r, t), PartialInput));
        app.MapPost("/api/saves/partial/confirm", async Task<IResult> (HttpContext context) => await ImportOperation(context, true,
            ImportProgress.PartialConfirm, (b, e, p, r, t) => Partial(context, true, b, e, p, r, t), PartialInput));
        app.MapPost("/api/saves/new", async Task<IResult> (HttpContext context) =>
        {
            string? id = null;
            var result = await SaveOperation(context, async (epoch, participant) => id = await session.SaveNewSlot(epoch, participant));
            return id == null ? result : Results.Ok(new { status = "confirmed", id });
        });
        app.MapPost("/api/saves/{id}/save", (HttpContext context, string id) => SaveOperation(context, async (epoch, participant) =>
        {
            if (session.Bootstrap().WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch");
            await session.Checkpoint(id, epoch, participant);
        }));
        app.MapPost("/api/saves/{id}/delete", (HttpContext context, string id) => SaveOperation(context, async (epoch, _) =>
        {
            if (session.Bootstrap().WorldEpoch != epoch) throw new InvalidOperationException("staleEpoch");
            await session.DeleteSlot(id);
        }));
        app.MapPost("/api/saves/{id}/load", (HttpContext context, string id) => SaveOperation(context, (epoch, participant) => session.LoadSlot(id, epoch, participant)));
        if (app.Services.GetService<ImportJobs>() is { } imports) app.MapLegacyImports(imports, session, Identity);
        // Developer scenarios are mapped only when explicitly enabled (off by default).
        if (app.Configuration.GetValue<bool>(DevScenarioEndpoints.EnabledKey)) app.MapDevScenarios(session, Identity);
        app.MapGet("/api/session", async (HttpContext context) =>
        {
            if (!Authorized(context)) { context.Response.StatusCode = 401; return; }
            if (!Compatible(context)) { context.Response.StatusCode = 426; return; }
            if (!context.WebSockets.IsWebSocketRequest) { context.Response.StatusCode = 400; return; }
            var peer = session.Connect(out var refusal, DateTimeOffset.UtcNow, Identity(context), context.Request.Cookies[CookieName],
                appliedRevisions: context.Request.Query["appliedRevisions"] == "true", presence: context.Request.Query["presence"] == "true",
                checkpointStatus: context.Request.Query["checkpointStatus"] == "true", worldLoading: context.Request.Query["worldLoading"] == "true");
            if (peer == null)
            {
                // Browsers hide the HTTP status of a failed WebSocket, so one that asks gets the reason as a close code.
                if (refusal is { } reason && context.Request.Query["refusalReason"] == "true") await Refuse(context, reason);
                else context.Response.StatusCode = 409;
                return;
            }
            try
            {
                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, peer.Stop.Token);
                var sender = Send(socket, peer, session, app.Logger, linked.Token);
                var receiver = Receive(socket, peer, session, linked.Token, app.Logger);
                await Task.WhenAny(sender, receiver);
                linked.Cancel(); socket.Abort();
                try { await Task.WhenAll(sender, receiver); }
                catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or JsonException or InvalidDataException) { }
            }
            finally { session.Disconnect(peer, DateTimeOffset.UtcNow); }
        });
    }
    private static async Task Refuse(HttpContext context, ConnectRefusal refusal)
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try { await socket.CloseAsync((WebSocketCloseStatus)refusal, JsonNamingPolicy.CamelCase.ConvertName(refusal.ToString()), timeout.Token); }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException) { }
    }
    // One IPv6 subscriber holds a whole /64, so it counts as one client.
    internal static string AccessClient(IPAddress? address)
    {
        if (address == null) return "";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8)) : address.ToString();
    }
    private sealed record ParticipantAccess(string Id, string Role, string Secret);
    private sealed record AccessRequest(string Secret);
    private static bool Equal(string? left, string? right) => left != null && right != null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
    private static bool Permitted(HttpContext context, IConfiguration configuration, string? secret)
    {
        if (secret == null && (!IPAddress.TryParse(context.Connection.RemoteIpAddress?.ToString(), out var ip) || !IPAddress.IsLoopback(ip)
            || !(context.Request.Host.Host is "127.0.0.1" or "localhost" or "[::1]" or "::1"))) return false;
        var origin = context.Request.Headers.Origin.ToString();
        if (context.Request.Headers["Sec-Fetch-Site"] == "cross-site") return false;
        if (origin.Length == 0) return true; // CLI clients still need the operator credential remotely.
        var own = $"{context.Request.Scheme}://{context.Request.Host}";
        var allowed = configuration.GetSection("FreeTrainOnline:AllowedOrigins").Get<string[]>() ?? [];
        return origin == own || allowed.Contains(origin, StringComparer.Ordinal);
    }
    private static async Task Send(WebSocket socket, NetworkSession.Peer peer, NetworkSession session, ILogger logger,
        CancellationToken cancellationToken)
    {
        while (await session.NextOutput(peer, cancellationToken) is { } work)
        {
            var message = session.PrepareOutput(work);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            try
            {
                if (message is JoinMessage or SnapshotMessage)
                {
                    if (!session.MarkTransfer(peer, work)) return;
                    if (!await SendTransfer(socket, peer, session, work, message, logger, timeout)) return;
                }
                else
                {
                    var bytes = OutboundWire.Serialize(message);
                    if (!session.RecordOutput(peer, work, message, bytes.Length)) return;
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    var sending = Stopwatch.GetTimestamp();
                    await socket.SendAsync(bytes, WebSocketMessageType.Text, true, timeout.Token);
                    if (logger.IsEnabled(LogLevel.Debug))
                        LogOutput(logger, peer, session, work, message, bytes.Length, sending);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or WebSocketException &&
                !cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
            {
                session.OutputDeadline(peer, work);
                return;
            }
            session.CompleteOutput(peer, work);
        }
    }
    private static async Task<bool> SendTransfer(WebSocket socket, NetworkSession.Peer peer, NetworkSession session,
        NetworkSession.OutputWork work, WireMessage message, ILogger logger, CancellationTokenSource timeout)
    {
        var started = Stopwatch.GetTimestamp();
        timeout.CancelAfter(NetworkSession.TransferBudget);
        await stateWriters.WaitAsync(timeout.Token);
        try
        {
            var packing = Stopwatch.GetTimestamp();
            var packed = StateTransfer.Serialize(message);
            var snapshot = message is JoinMessage join ? join.Snapshot : (SnapshotMessage)message;
            var chunked = packed.Length > StateTransfer.InlineBytes || snapshot.Terrain?.Cells.Length > 4096;
            ReadOnlyMemory<byte> inline = chunked ? ReadOnlyMemory<byte>.Empty :
                JsonSerializer.SerializeToUtf8Bytes<WireMessage>(message, NetworkSession.Json);
            var sending = Stopwatch.GetTimestamp();
            if (!session.RecordOutput(peer, work, message, chunked ? packed.Length : inline.Length)) return false;

            // Budget for base64 and chunk headers at roughly 5 Mbit/s, capped
            // by the full-state deadline that also includes writer wait.
            var estimatedBytes = chunked ? packed.Length * 1.36 : inline.Length;
            var remaining = NetworkSession.TransferBudget - Stopwatch.GetElapsedTime(started);
            timeout.Token.ThrowIfCancellationRequested();
            timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1,
                Math.Min(remaining.TotalMilliseconds, 5_000 + estimatedBytes / 500))));
            long wireBytes = 0;
            if (chunked)
            {
                foreach (var chunk in StateTransfer.Chunks(message, packed))
                {
                    var bytes = JsonSerializer.SerializeToUtf8Bytes<WireMessage>(chunk, NetworkSession.Json);
                    await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
                    wireBytes += bytes.Length;
                }
            }
            else
            {
                await socket.SendAsync(inline, WebSocketMessageType.Text, true, timeout.Token);
                wireBytes = inline.Length;
            }
            logger.LogDebug("Session {Transfer} {WorldEpoch}/{Revision} to {ConnectionId}: {WireBytes} bytes, " +
                "writer wait {WaitMilliseconds:F1} ms, packing {PackingMilliseconds:F1} ms, sending {SendMilliseconds:F1} ms",
                message is JoinMessage ? "join" : "snapshot", snapshot.WorldEpoch, snapshot.Revision, peer.Participant.ConnectionId,
                wireBytes, Stopwatch.GetElapsedTime(started, packing).TotalMilliseconds,
                Stopwatch.GetElapsedTime(packing, sending).TotalMilliseconds, Stopwatch.GetElapsedTime(sending).TotalMilliseconds);
            if (logger.IsEnabled(LogLevel.Debug))
                LogOutput(logger, peer, session, work, message, wireBytes, sending);
            return true;
        }
        finally { stateWriters.Release(); }
    }
    private static void LogOutput(ILogger logger, NetworkSession.Peer peer, NetworkSession session,
        NetworkSession.OutputWork work, WireMessage message, long bytes, long sending)
    {
        var sendMs = Stopwatch.GetElapsedTime(sending).TotalMilliseconds;
        var now = DateTimeOffset.UtcNow;
        var backlog = session.Backlog(peer, now);
        logger.LogDebug("Session output {ParticipantId} {MessageType} {WorldEpoch}/{Revision} " +
            "target={TargetUnixMs} sent={SentUnixMs} bytes={Bytes} sendMs={SendMs:F3} queued={QueuedBytes} " +
            "inFlight={InFlightBytes} awaiting={AwaitingBytes} oldestMs={OldestMs:F3}",
            peer.Participant.ParticipantId, message.GetType().Name, work.Target?.Snapshot.WorldEpoch ?? 0,
            work.Target?.Snapshot.Revision ?? 0, work.At.ToUnixTimeMilliseconds(), now.ToUnixTimeMilliseconds(), bytes,
            sendMs, backlog.QueuedBytes, backlog.InFlightBytes, backlog.AwaitingBytes, backlog.OldestMilliseconds);
    }
    private static async Task Receive(WebSocket socket, NetworkSession.Peer peer, NetworkSession session, CancellationToken cancellationToken, ILogger logger)
    {
        var buffer = new byte[MaximumMessageBytes + 1];
        while (!cancellationToken.IsCancellationRequested)
        {
            var length = 0;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            WebSocketReceiveResult frame;
            do
            {
                frame = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, length, buffer.Length - length), timeout.Token);
                if (frame.MessageType == WebSocketMessageType.Close)
                {
                    if((int?)frame.CloseStatus is 4001 or 4002)
                        logger.LogWarning("Client requested session recovery ({Code}): {Reason}",(int?)frame.CloseStatus,
                            frame.CloseStatusDescription?.Replace('\r',' ').Replace('\n',' ').Replace('\t',' '));
                    return;
                }
                if (frame.MessageType != WebSocketMessageType.Text || (length += frame.Count) > MaximumMessageBytes) throw new InvalidDataException("Message limit/type.");
            } while (!frame.EndOfMessage);
            if (!session.Touch(peer, DateTimeOffset.UtcNow)) return;
            var message = JsonSerializer.Deserialize<WireMessage>(buffer.AsSpan(0, length), NetworkSession.Json);
            switch (message)
            {
                case CommandMessage command when Valid(command):
                    var result = await session.Submit(peer, command, DateTimeOffset.UtcNow).WaitAsync(cancellationToken);
                    session.Reply(peer, result); break;
                case ResyncMessage: session.Resync(peer); break;
                case StateAppliedMessage applied when session.Acknowledge(peer, applied, DateTimeOffset.UtcNow): break;
                case HeartbeatMessage: break;
                case InputResetMessage: session.ResetInput(peer); break;
                default: throw new InvalidDataException("Unexpected message.");
            }
        }
    }
    internal static bool Valid(CommandMessage command) => !string.IsNullOrWhiteSpace(command.RequestId) && command.RequestId.Length <= 128 && command.ExpectedWorldEpoch >= 0 && command.Payload switch
    {
        DeployFleetCommand deploy => deploy.Query is {} q && q.TrainId>0 && q.ExpectedWorldEpoch>=0 && q.ExpectedRevision>=0 && q.ExpectedMinute>=0 &&
            q.ExpectedContentVersion==ProtocolIdentity.MixedContent && (q.Action=="place"&&q.Tail!=null||(q.Action is "withdraw" or "reverse")&&q.Tail==null&&!q.Reverse),
        TradeFleetCommand trade => trade.Query != null && trade.ExpectedPrice >= 0,
        ManageFleetControllerCommand manage => manage.ControllerId>=0 && manage.ExpectedRevision>=0 &&
            manage.Action is "create" or "rename" or "copy" or "configure" or "delete" or "cleanJunctions" && manage.Name is {Length: <= 256} &&
            (manage.ExpectedGeometryRevision==null || manage.ExpectedGeometryRevision>=0) &&
            (manage.Junctions==null || manage.Junctions.Length<=1 && manage.Junctions.All(j=>j!=null && j.Location!=null && j.DefaultRoute is "straight" or "curve")) &&
            (manage.Harbors==null || manage.Harbors.Length<=1 && manage.Harbors.All(h=>h!=null && h.Location!=null && h.Kind is "pass" or "fixed" or "daily" or "advanced")),
        EditFleetRuleCommand edit => edit.ControllerId>0 && edit.ExpectedRevision>=0 && edit.Location!=null &&
            edit.SettingKind is "harbor" or "junction" && edit.Operation is "add" or "replace" or "copy" or "move" or "remove" or "clear" or "append" &&
            (edit.RulesBase64==null || edit.RulesBase64.Length<=8192) &&
            edit.Index is >=-1 and <1024 && edit.Offset is >=-1 and <=1 && (edit.ExpectedGeometryRevision==null || edit.ExpectedGeometryRevision>=0),
        AssignFleetControllerCommand assign => assign.TargetKind is "train" or "group" && assign.TargetId>0 &&
            assign.ControllerId>0 && assign.ExpectedRevision>=0 && assign.ExpectedControllerRevision>=0,
        ManageFleetGroupCommand group => group.Action is "create" or "rename" or "move" && group.TargetKind is "train" or "group" &&
            group.TargetId>=0 && group.ExpectedRevision>=0 && group.Name is {Length: <=256} &&
            (group.ParentId==null || group.ParentId>=0) && (group.ExpectedParentRevision==null || group.ExpectedParentRevision>=0),
        ConfigureFleetColorCommand color => color.ExpectedRevision>=0 && color.Configuration is {} c && c.Template!=null &&
            new[]{c.Body,c.Line1,c.Line2,c.Line3}.All(v=>v is {Length:7}),
        ConfigureCitySettingsCommand settings => settings.Expected != null && settings.Settings != null,
        // P8-05 economy command (missing from this shape check until P8-06): the
        // session revalidates subject, action, quote and cost and names its refusal.
        InvestStadiumCommand invest => invest.Query is {Subject: not null, Id: not null} q && q.ExpectedWorldEpoch >= 0 &&
            q.ExpectedRevision >= 0 && q.ExpectedMinute >= 0 && q.ExpectedContentVersion != null && invest.Action != null && invest.ExpectedCost >= 0,
        // P8-09: the session revalidates subject, action, listing/ownership and price.
        TradeSubsidiaryCommand trade => trade.Query is {Subject: not null, Id: not null} q2 && q2.ExpectedWorldEpoch >= 0 &&
            q2.ExpectedRevision >= 0 && q2.ExpectedMinute >= 0 && q2.ExpectedContentVersion != null && trade.Action != null && trade.ExpectedPrice >= 0,
        // P8-11: the session revalidates the bank quote, status, term, limit,
        // cash, selection and payout and names its refusal.
        BorrowBankCommand borrow => Economy(borrow.Query) && borrow.Amount > 0 && borrow.Years > 0,
        DepositBankCommand deposit => Economy(deposit.Query) && deposit.Amount > 0 && deposit.Years > 0,
        RepayBankCommand repay => Economy(repay.Query) && repay.Amount > 0 && repay.Loans is {Length: > 0 and <= ProtocolIdentity.MaximumBankAssets},
        CancelDepositCommand cancel => Economy(cancel.Query) && cancel.Mode != null && cancel.ExpectedAmount >= 0 &&
            cancel.Deposits is {Length: > 0 and <= ProtocolIdentity.MaximumBankAssets},
        // P8-15: the session revalidates subject, action, price, quantity and cash.
        TradeStockCommand stock => Economy(stock.Query) && stock.Action != null && stock.Amount > 0 && stock.ExpectedPrice >= 0,
        // P8-19: the session trims, bounds and fences the names.
        RenameStadiumCommand rename => rename.OwnerId > 0 && rename.StadiumName is {Length: <= 1024} && rename.TeamName is {Length: <= 1024} &&
            rename.ExpectedStadiumName is null or {Length: <= 1024} && rename.ExpectedTeamName is null or {Length: <= 1024},
        // P8-08: positive amounts; the session admits only the three offers.
        ConfigureBankruptcyCommand bankruptcy => bankruptcy.ExpectedIncrement > 0 && bankruptcy.Increment > 0,
        ConfigureDefaultBellCommand bell => Bell(bell.Expected) && Bell(bell.Bell),
        // The session trims, bounds and fences the texts.
        ConfigureWorldInfoCommand info => info.Expected?.Name != null && info.Info?.Name != null,
        RenameFleetCommand rename => rename.TrainId > 0 && rename.ExpectedRevision >= 0 && rename.Name is {Length: <= 256},
        AcquireControlCommand acquire => !string.IsNullOrWhiteSpace(acquire.TrainId),
        ReleaseControlCommand release => !string.IsNullOrWhiteSpace(release.TrainId) && !string.IsNullOrWhiteSpace(release.LeaseId),
        EditPlatformPropertiesCommand edit => edit.Query != null && edit.Query.PlatformId > 0 &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 && edit.Query.ExpectedPlatformRevision >= 0 &&
            edit.Name is {Length: <= 128} && Bell(edit.Bell) &&
            (edit.HostId == null || edit.HostId > 0) && edit.ExpectedHostRevision >= 0 && edit.ExpectedStationRevision >= 0,
        RenameStationCommand rename => rename.ExpectedRevision >= 0 && !string.IsNullOrWhiteSpace(rename.StationId) && rename.Name != null,
        RemoveTrackCommand remove => remove.ExpectedRevision >= 0 && remove.Position != null,
        RemoveObjectCommand remove => remove.Query != null && remove.Query.Position != null &&
            remove.Query.ExpectedWorldEpoch >= 0 && remove.Query.ExpectedGeometryRevision >= 0 &&
            (remove.Query.End == null ? remove.Query.ExpectedEntityId > 0 && remove.Query.ExpectedEntityRevision >= 0 :
                remove.Query.ExpectedEntityId == 0 && remove.Query.ExpectedEntityRevision == 0) &&
            remove.Query.ExpectedContentVersion is TerrainProfile.ContentVersion or ProtocolIdentity.MixedContent,
        SetAuthoringModeCommand mode => mode.ExpectedGeometryRevision >= 0,
        EditSlopeCommand edit => edit.Query != null && edit.Query.Position != null &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 &&
            edit.Query.ExpectedContentVersion is "terrain-content-1" or "mixed-railway-content-1" &&
            edit.Query.Action is "lay" or "remove" && edit.Query.Climb is 0 or 2 or 4 or 6,
        CancelCityConstructionCommand cancel => cancel.Query is {} city && city.ExpectedWorldEpoch>=1 && city.ExpectedRevision>=0 &&
            city.ExpectedMinute>=0 && city.OwnerId>=1 && city.ExpectedOwnerRevision>=0 && city.ExpectedContentVersion==ProtocolIdentity.MixedContent,
        TradeLandCommand trade => trade.Query is {Anchor:not null,End:not null} land && trade.ExpectedAmount>=0 &&
            land.ExpectedWorldEpoch>=1 && land.ExpectedGeometryRevision>=0 && land.ExpectedMinute>=0 && land.Action is "buy" or "sell" or "cover" or "removeCover" or "bulldoze" or "fence",
        EditFixedCityCommand edit => edit.Query != null && edit.Query.Position != null && edit.ExpectedCost >= 0 &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 && edit.Query.ExpectedMinute >= 0 &&
            edit.Query.ExpectedContentVersion is "terrain-content-1" or "mixed-railway-content-1" &&
            (edit.Query.Action == "place" && edit.Query.Definition is {PackId.Length: > 0 and <= 512, ContributionId.Length: > 0 and <= 512, RecipeId.Length: > 0 and <= 512} && edit.Query.OwnerId == 0 && edit.Query.ExpectedOwnerRevision == 0 ||
             edit.Query.Action == "remove" && edit.Query.Definition == null && edit.Query.OwnerId > 0 && edit.Query.ExpectedOwnerRevision >= 0),
        EditStationBuildingCommand edit => edit.Query != null && edit.Query.Position != null && edit.ExpectedCost >= 0 &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 && edit.Query.ExpectedMinute >= 0 &&
            edit.Query.ExpectedContentVersion is "terrain-content-1" or "mixed-railway-content-1" &&
            (edit.Query.Action == "place" && edit.Query.Definition is {PackId.Length: > 0 and <= 512, ContributionId.Length: > 0 and <= 512, RecipeId.Length: > 0 and <= 512} && edit.Query.StationId == 0 && edit.Query.ExpectedStationRevision == 0 ||
             edit.Query.Action == "remove" && edit.Query.Definition == null && edit.Query.StationId > 0 && edit.Query.ExpectedStationRevision >= 0),
        EditPassageCommand edit => edit.Query != null && edit.Query.From != null && edit.Query.To != null && edit.ExpectedCost == 0 &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 && edit.Query.ExpectedMinute >= 0 &&
            edit.Query.ExpectedContentVersion is "terrain-content-1" or "mixed-railway-content-1" &&
            edit.Query.Action is "place" or "remove" && edit.Query.Material is "concrete" or "brown" or "green" &&
            edit.Query.Part is "passage" or "stairs" && (edit.Query.Part != "stairs" || edit.Query.From == edit.Query.To),
        EditThinPlatformCommand edit => edit.Query != null && edit.Query.Position != null && edit.ExpectedCost >= 0 &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 && edit.Query.ExpectedMinute >= 0 &&
            edit.Query.ExpectedContentVersion is "terrain-content-1" or "mixed-railway-content-1" &&
            edit.Query.Direction is 0 or 2 or 4 or 6 && edit.Query.Length is >= 1 and <= 100 &&
            (edit.Query.Action == "place" && edit.Query.PlatformId == 0 && edit.Query.ExpectedPlatformRevision == 0 ||
             edit.Query.Action == "remove" && edit.Query.PlatformId > 0 && edit.Query.ExpectedPlatformRevision >= 0),
        EditWidePlatformCommand edit => edit.Query != null && edit.Query.Position != null && edit.ExpectedCost >= 0 &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 && edit.Query.ExpectedMinute >= 0 &&
            edit.Query.ExpectedContentVersion is "terrain-content-1" or "mixed-railway-content-1" &&
            edit.Query.Direction is 0 or 2 or 4 or 6 && edit.Query.Length is >= 1 and <= 100 &&
            (edit.Query.Action == "place" && edit.Query.PlatformId == 0 && edit.Query.ExpectedPlatformRevision == 0 ||
             edit.Query.Action is ("remove" or "addLane" or "removeLane") && edit.Query.PlatformId > 0 && edit.Query.ExpectedPlatformRevision >= 0),
        EditRailwayCommand edit => edit.Query != null && edit.Query.From != null && edit.Query.To != null &&
            edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 &&
            edit.Query.ExpectedContentVersion is "terrain-content-1" or "mixed-railway-content-1" &&
            edit.Query.Action is "lay" or "remove" && edit.Query.Routing is "closest" or "source" or "alternate" &&
            edit.Query.Infrastructure is "normal" or "bridge" or "girder" or "tunnel" or "garage" or "signal" or "pole" or "stationary" or "speed" or "road" or "car" or "accessory" &&
            (edit.Query.Infrastructure == "car" && edit.Query.Action == "lay"
                ? edit.Query.CarType is {Length: > 0 and <= 512} && edit.Query.CarColor is >= 0 and < 256
                : edit.Query.CarType == null && edit.Query.CarColor == null) &&
            (edit.Query.Infrastructure == "accessory" && edit.Query.Action == "lay"
                ? edit.Query.AccessoryType is {Length: > 0 and <= 512} : edit.Query.AccessoryType == null) &&
            (edit.Query.Infrastructure == "road"
                ? edit.Query.Routing == "source" && edit.Query.ExpectedMinute >= 0 &&
                    (edit.Query.Action == "lay" ? edit.Query.RoadDefinition is {PackId.Length: > 0 and <= 512, ContributionId.Length: > 0 and <= 512, RecipeId.Length: > 0 and <= 512}
                        : edit.Query.RoadDefinition == null)
                : edit.Query.RoadDefinition == null) &&
            edit.Query.StationaryType is {Length: <= 512} &&
            edit.Query.Speed is "low" or "medium" or "fast" && edit.Query.SpeedClimb is 0 or 2 or 4 or 6 &&
            (edit.Query.Infrastructure != "speed" || !edit.Query.SpeedSlope || edit.Query.From == edit.Query.To) &&
            edit.Query.PoleType is {Length: > 0 and <= 512} &&
            edit.Query.SignalDirection is 0 or 2 or 4 or 6 &&
            edit.Query.SignalType is {Length: > 0 and <= 512} &&
            edit.Query.TunnelRouting is "exact" or "portals" or "portals-auto",
        LinkSignalCommand link => link.Signal != null && link.Expected is {Length: <= SessionHost.MaximumSignalPoints} && link.Points is {Length: <= SessionHost.MaximumSignalPoints} &&
            !link.Expected.Contains(null) && !link.Points.Contains(null),
        EditCornerCommand edit => edit.Query != null && edit.Query.Position != null && edit.Query.ExpectedWorldEpoch >= 0 && edit.Query.ExpectedGeometryRevision >= 0 && (edit.Query.Action is "raise" or "lower" or "placeTerrace" or "removeTerrace" or "placeCut" or "removeCut" or "plantForest" or "placeCreek" || edit.Query.Action == "repair" && edit.Query.Rectangle != null),
        BuildTrackCommand build => build.Position != null && build.Shape != null,
        SetControllerCommand controller => controller.ExpectedRevision >= 0 && !string.IsNullOrWhiteSpace(controller.TrainId) && !string.IsNullOrWhiteSpace(controller.LeaseId) && controller.Controller is "manual" or "automatic",
        ControllerInputCommand input => input.InputSequence >= 0 && !string.IsNullOrWhiteSpace(input.TrainId) && !string.IsNullOrWhiteSpace(input.LeaseId),
        SetPlaybackRateCommand rate => SessionHost.IsPlaybackRate(rate.Rate),
        RunCommand or PauseCommand or StepCommand => true,
        _ => false
    };
    // P8-11 bank commands: an economy query with every fence present; the session
    // checks subject, id, content version and quote.
    private static bool Bell(DefinitionRead? d) =>
        d is {PackId.Length: > 0 and <= 512, ContributionId.Length: > 0 and <= 512, RecipeId.Length: > 0 and <= 512};
    private static bool Economy(EconomyQuery? q) => q is {Subject: not null, Id: not null, ExpectedContentVersion: not null} &&
        q.ExpectedWorldEpoch >= 0 && q.ExpectedRevision >= 0 && q.ExpectedMinute >= 0;
}
