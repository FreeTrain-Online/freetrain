using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Persistence;

// Only the current save format is supported during parity implementation.
public static class SaveCodec
{
    public const int MaximumBytes = ProtocolIdentity.MaximumStateBytes;
    // Save 16 stores city heat as compact Single buffers (HeatCodec); Save 15 is refused.
    public const int Version = 16;
    public sealed record MapData(int Width, int Height, int Levels, string CoordinateSystem);
    public sealed record RailData(int X, int Y, int Z, int Pattern, long EntityId);
    public sealed record SpatialData(long NextEntityId, SpatialEntityRead[] Entities);
    public sealed record Document(int SaveVersion, string Ruleset, string ContentVersion,
        RequiredPackRead[] RequiredPacks, MapData Map, RailData[] Rails, ClockState Clock, bool Paused, RandomStreamsState Random, SpatialData Spatial,
        long Revision = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PackedTerrainRead? PackedTerrain = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MixedRead? Mixed = null);
    public sealed class LoadedWorld
    {
        public ReferenceWorld? Reference { get; }
        public TerrainSessionState? Terrain { get; }
        public MixedSessionState? Mixed { get; }
        internal LoadedWorld(ReferenceWorld? reference, TerrainSessionState? terrain, MixedSessionState? mixed = null)
        { Reference = reference; Terrain = terrain; Mixed = mixed; }
    }
    private static readonly JsonSerializerOptions Json = new(WireJson.CreateOptions())
        { PropertyNameCaseInsensitive = false, NumberHandling = JsonNumberHandling.Strict, Converters = { new SavedHeatConverter() } };

    public static byte[] Write(ReferenceWorld world) => JsonSerializer.SerializeToUtf8Bytes(new Document(Version,
        ProtocolIdentity.ReferenceRuleset, ProtocolIdentity.ReferenceContent, ProtocolIdentity.ReferencePacks,
        new(world.Space.HorizontalSize, world.Space.VerticalSize, world.Space.Levels, "hv"),
        world.Rails.OrderBy(r => r.Position.X).ThenBy(r => r.Position.Y).ThenBy(r => r.Position.Z)
            .Select(r => new RailData(r.Position.X,r.Position.Y,r.Position.Z,r.Pattern,r.EntityId)).ToArray(), world.Clock.Capture(), world.Paused, world.Random.Capture(),
        new(world.Spatial.NextEntityId, world.Spatial.Entities.Select(e => new SpatialEntityRead(e.Id,e.Revision,
            new(e.Definition.PackId,e.Definition.ContributionId,e.Definition.RecipeId),new(e.Anchor.X,e.Anchor.Y,e.Anchor.Z),
            e.Footprint.Members.Select(m => new VoxelMemberRead(new(m.Offset.X,m.Offset.Y,m.Offset.Z),m.Transparent)).ToArray(),
            e.Owned,e.SilentlyReclaimable,e.Value)).ToArray())), Json);

    public static byte[] Write(TerrainSessionState state)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(TerrainDocument(state),Json);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("saveTooLarge");
        return bytes;
    }
    private static Document TerrainDocument(TerrainSessionState state)
    {
        var world = state.World;
        return new Document(Version, TerrainProfile.Ruleset, TerrainProfile.ContentVersion,
            world.Profile.Packs.Select(p => new RequiredPackRead(p.Id, p.Version)).ToArray(),
            new(world.Space.HorizontalSize, world.Space.VerticalSize, world.Space.Levels, "hv"), [],
            state.Clock.Capture(), state.Paused, state.Random.Capture(),
            new(world.Spatial.NextEntityId, []), Revision: state.Revision, PackedTerrain: PackedTerrain.Capture(state));
    }
    public static byte[] Write(MixedSessionState state)
    {
        MixedWire.ValidateAdmission(state);
        var terrain = TerrainDocument(state.CaptureTerrain());
        var bytes = JsonSerializer.SerializeToUtf8Bytes(terrain with { Ruleset = ProtocolIdentity.MixedRuleset,
            ContentVersion = ProtocolIdentity.MixedContent, Spatial = new(state.World.Spatial.NextEntityId,MixedWire.RailwayEntities(state.World)),
            Mixed = MixedWire.Read(state) },Json);
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("saveTooLarge");
        return bytes;
    }
    // An upper bound on canonical JSON, without encoding the immutable grid on
    // the command FIFO. Every possible trusted definition is included; the two
    // base64 buffers have exact lengths. Save/write still enforces actual bytes.
    public static long TerrainSaveUpperBound(TerrainSessionState state)
    {
        var w = state.World; var p = state.Provenance;
        var packed = new PackedTerrainRead(PackedTerrain.Format, w.Name, w.WaterLevel, state.ConstructionMode,
            w.Revision, w.Spatial.NextEntityId, new(p.Profile,p.Source,p.RequestHash,p.RequestJson),
            w.Profile.Definitions.Select(d => new DefinitionRead(d.Reference.PackId,d.Reference.ContributionId,d.Reference.RecipeId)).ToArray(),
            [], w.Occupants.Length, [], w.Info.Author, w.Info.Description);
        var header = new Document(Version,TerrainProfile.Ruleset,TerrainProfile.ContentVersion,
            w.Profile.Packs.Select(p => new RequiredPackRead(p.Id,p.Version)).ToArray(),
            new(w.Space.HorizontalSize,w.Space.VerticalSize,w.Space.Levels,"hv"),[],state.Clock.Capture(),state.Paused,
            state.Random.Capture(),new(w.Spatial.NextEntityId,[]),state.Revision,packed);
        return checked(JsonByteCount.Count(header,Json,MaximumBytes) +
            4 * ((w.Cells.Length + 2L) / 3) + 4 * ((PackedTerrain.HeaderBytes * (long)w.Occupants.Length + 3 * w.RealizedTreeCount + 2) / 3));
    }
    public static void ValidateTerrainAdmission(TerrainSessionState state)
    {
        if (TerrainSaveUpperBound(state) > MaximumBytes) throw new InvalidDataException("saveTooLarge");
    }
    // Canonical candidate bytes include actual state and metadata; no generator is run on load/commit.
    public static string Digest(TerrainSessionState state) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Write(state)));
    public static ReferenceWorld Read(ReadOnlySpan<byte> bytes) => ReadWorld(bytes).Reference ?? throw new InvalidDataException("incompatibleSave");
    public static LoadedWorld ReadWorld(ReadOnlySpan<byte> bytes,
        Func<string, string, IEnumerable<TerrainPack>, TerrainProfile?>? terrainResolver = null,
        Func<string, string, IEnumerable<TerrainPack>, RailwayProfile?>? railwayResolver = null,
        TrainCallback? trainCallback = null, StationCallback? stationCallback = null,
        CityScheduledCallback? cityCallback = null, Func<MixedWorld,CityStructure,long>? cityLandValue = null,
        EconomyScheduledCallback? economyCallback = null)
    {
        if (bytes.Length > MaximumBytes) throw new InvalidDataException("saveTooLarge");
        try
        {
            using var parsed = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("saveVersion", out var version)
                || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number <= 0)
                throw new InvalidDataException("invalidSave");
            if (number != Version || !root.TryGetProperty("ruleset", out var ruleset)
                || ruleset.ValueKind != JsonValueKind.String
                || ruleset.GetString() is not (ProtocolIdentity.ReferenceRuleset or TerrainProfile.Ruleset or ProtocolIdentity.MixedRuleset))
                throw new InvalidDataException("incompatibleSave");
            CheckEnvelope(root, ruleset.GetString() != ProtocolIdentity.ReferenceRuleset, ruleset.GetString() == ProtocolIdentity.MixedRuleset);
            var containers = 0;
            CheckUniqueProperties(root, ref containers);
            if (!root.TryGetProperty("revision", out _)) throw new JsonException("Missing revision.");
            var data = JsonSerializer.Deserialize<Document>(bytes, Json) ?? throw new JsonException("The save is empty.");
            if (data.Random.Version != RandomStreams.Version || data.Random.Algorithm != GameRandom.Algorithm)
                throw new InvalidDataException("incompatibleSave");
            if (data.Ruleset == ProtocolIdentity.MixedRuleset)
            {
                var packs = data.RequiredPacks.Select(p => new TerrainPack(p.Id,p.Version)).ToArray();
                var mixedProfile = railwayResolver?.Invoke(data.Ruleset,data.ContentVersion,packs) ?? throw new InvalidDataException("incompatibleSave");
                // W1: a resolver may answer with a profile whose packs cover the save's (widened on load).
                if (data.ContentVersion != ProtocolIdentity.MixedContent ||
                    !mixedProfile.Terrain.Covers(TerrainProfile.Ruleset,TerrainProfile.ContentVersion,packs)) throw new InvalidDataException("incompatibleSave");
                if (data.Map.CoordinateSystem != "hv" || data.Rails.Length != 0 || data.PackedTerrain == null || data.Mixed == null ||
                    data.Spatial.NextEntityId != data.Mixed.NextEntityId) throw new JsonException("The map, terrain and city data do not belong together.");
                FleetWire.ValidateQueue(data.Mixed,data.Clock);
                var t = data.PackedTerrain.Restore(new(data.Map.Width,data.Map.Height,data.Map.Levels,"hv"),mixedProfile.Terrain,
                    data.Clock,data.Paused,data.Random,data.Revision, MixedWire.TunnelBackups(data.Mixed,mixedProfile),MixedWire.ConstructionBindings(data.Mixed));
                var construction = MixedWire.Restore(data.Mixed,mixedProfile,t.World,data.Spatial.Entities);
                var state = new MixedSessionState(construction,t.Provenance,t.ConstructionMode,data.Clock,data.Paused,data.Random,data.Revision,trainCallback,stationCallback,cityCallback,cityLandValue,economyCallback,
                    MixedWire.DefaultBell(data.Mixed),MixedWire.Weather(data.Mixed));
                MixedWire.ValidateAdmission(state);
                return new(null,null,state);
            }
            if (data.Mixed != null) throw new JsonException("City data in a world without a city.");
            if (data.Ruleset == TerrainProfile.Ruleset)
            {
                var terrainProfile = terrainResolver?.Invoke(data.Ruleset, data.ContentVersion,
                    data.RequiredPacks.Select(p => new TerrainPack(p.Id, p.Version)))
                    ?? throw new InvalidDataException("incompatibleSave");
                if (!terrainProfile.Covers(data.Ruleset, data.ContentVersion,
                    data.RequiredPacks.Select(p => new TerrainPack(p.Id, p.Version)))) throw new InvalidDataException("incompatibleSave");
                if (data.Map.CoordinateSystem != "hv" || data.Rails.Length != 0 || data.PackedTerrain == null ||
                    data.Spatial.Entities.Length != 0 || data.Spatial.NextEntityId != data.PackedTerrain.NextEntityId) throw new JsonException("The map and terrain data do not belong together.");
                return new(null, data.PackedTerrain.Restore(new(data.Map.Width, data.Map.Height, data.Map.Levels, "hv"),
                    terrainProfile, data.Clock, data.Paused, data.Random, data.Revision));
            }
            if (data.PackedTerrain != null || data.Revision != 0) throw new JsonException("Terrain data in a world without terrain.");
            var profile = WorldProfiles.Resolve(data.Ruleset, data.ContentVersion, data.RequiredPacks);
            if (profile != WorldProfiles.Reference || data.Map.CoordinateSystem != profile.CoordinateSystem)
                throw new InvalidDataException("incompatibleSave");
            if (data.Rails.Any(r => r == null) || data.Spatial.Entities.Any(e => e == null || e.Definition == null || e.Anchor == null || e.Footprint == null || e.Footprint.Any(m => m == null || m.Offset == null))) throw new JsonException("An object of the world is incomplete.");
            if (data.Spatial.Entities.Any(e => !profile.Contains(e.Definition))) throw new InvalidDataException("incompatibleSave");
            var spatial = new SpatialState(data.Spatial.NextEntityId, data.Spatial.Entities.Select(e => new SpatialEntity(e.Id,e.Revision,
                new(e.Definition.PackId,e.Definition.ContributionId,e.Definition.RecipeId),new(e.Anchor.X,e.Anchor.Y,e.Anchor.Z),
                new(e.Footprint.Select(m => new VoxelMember(new(m.Offset.X,m.Offset.Y,m.Offset.Z),m.Transparent))),
                e.Owned,e.SilentlyReclaimable,e.Value)).ToImmutableArray());
            var world = new ReferenceWorld(data.Map.Width, data.Map.Height, data.Map.Levels,
                data.Rails.Select(r => new ReferenceRail(new(r.X,r.Y,r.Z),r.Pattern,r.EntityId)), spatial: spatial);
            world.RestoreTime(data.Clock, data.Paused);
            world.RestoreRandom(data.Random);
            return new(world, null);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or OverflowException or NullReferenceException or InvalidOperationException)
        { throw new InvalidDataException("invalidSave", ex); }
    }
    // The map size a save declares, read without decoding the world; null when the bytes are not a
    // readable save, which ReadWorld reports. It rejects duplicate properties, so the first is the one.
    public static (int Width, int Height)? PeekMapSize(ReadOnlySpan<byte> bytes)
    {
        try
        {
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 32 });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) return null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var map = reader.ValueTextEquals("map"u8);
                reader.Read();
                if (!map) { reader.Skip(); continue; }
                if (reader.TokenType != JsonTokenType.StartObject) return null;
                int? width = null, height = null;
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    var isWidth = reader.ValueTextEquals("width"u8); var isHeight = reader.ValueTextEquals("height"u8);
                    reader.Read();
                    if (isWidth || isHeight)
                    {
                        if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out var size) || size < 1) return null;
                        if (isWidth) width = size; else height = size;
                    }
                    else reader.Skip();
                }
                return width is { } w && height is { } h ? (w, h) : null;
            }
            return null;
        }
        catch (JsonException) { return null; }
    }
    private static JsonElement ArrayBound(JsonElement parent, string name, int maximum)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > maximum)
            throw new JsonException("Save array limit.");
        return value;
    }
    private static JsonElement ObjectProperty(JsonElement parent, string name)
        => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : throw new JsonException("Save object.");
    private static void CheckEnvelope(JsonElement root, bool terrain, bool mixed)
    {
        ArrayBound(root, "requiredPacks", 32); ArrayBound(root, "rails", 1024);
        ArrayBound(ObjectProperty(root, "spatial"), "entities", mixed ? ProtocolIdentity.MaximumWorldObjects : terrain ? 0 : 1024);
        ArrayBound(ObjectProperty(root, "clock"), "pending", Clock.MaximumPending);
        foreach (var stream in ArrayBound(ObjectProperty(root, "random"), "streams", RandomStreams.Ids.Length).EnumerateArray())
            ArrayBound(ObjectProperty(stream, "state"), "values", 55);
        if (mixed)
        {
            var state = ObjectProperty(root,"mixed");
            ArrayBound(state,"voxels",ProtocolIdentity.MaximumWorldObjects);
            ArrayBound(state,"slopes",ProtocolIdentity.MaximumWorldObjects / 8);
            if(state.TryGetProperty("city",out var city))
            {
                const int max=ProtocolIdentity.MaximumWorldObjects;
                var structures=ArrayBound(city,"structures",max);
                var count=ArrayBound(city,"properties",max).GetArrayLength()+(long)structures.GetArrayLength()+
                    ArrayBound(city,"ground",max).GetArrayLength()+ArrayBound(city,"fenceHosts",max).GetArrayLength();
                if(count>max) throw new JsonException("City owner limit.");
                long cells=0;
                foreach(var structure in structures.EnumerateArray())
                {
                    cells+=ArrayBound(structure,"construction",max).GetArrayLength();
                    ArrayBound(structure,"halves",2);
                }
                if(cells>max) throw new JsonException("City construction limit.");
                ArrayBound(city,"producers",max); ArrayBound(city,"fences",4*max); ArrayBound(city,"landCache",CityDevelopment.MaximumCachedSurfaces);
                foreach(var plan in ArrayBound(city,"plans",max).EnumerateArray()) ArrayBound(plan,"work",4);
                var heat=ObjectProperty(city,"heat");
                foreach(var field in new[]{"q","back","rho"})
                    if(!heat.TryGetProperty(field,out var buffer) || buffer.ValueKind!=JsonValueKind.String ||
                        buffer.GetString()!.Length>HeatCodec.MaximumEncodedLength(HeatCodec.MaximumCells))
                        throw new JsonException("Save heat limit.");
            }
            if (state.TryGetProperty("stationGraph", out var stations))
            {
                const int max = ProtocolIdentity.MaximumWorldObjects;
                var buildings = ArrayBound(stations,"buildings",max);
                var platforms = ArrayBound(stations,"platforms",max);
                var passages = ArrayBound(stations,"passages",max);
                if (buildings.GetArrayLength() + platforms.GetArrayLength() + passages.GetArrayLength() > max)
                    throw new JsonException("Station member limit.");
                long children = 0, yards = 0, memberships = 0;
                foreach (var platform in platforms.EnumerateArray())
                {
                    children += ArrayBound(platform,"children",max).GetArrayLength();
                    yards += ArrayBound(platform,"yards",max).GetArrayLength();
                }
                foreach (var building in buildings.EnumerateArray())
                    children += ArrayBound(building,"children",max).GetArrayLength();
                foreach (var listener in ArrayBound(stations,"listeners",max).EnumerateArray())
                    ArrayBound(listener,"stations",4);
                foreach (var membership in ArrayBound(stations,"listenerMemberships",buildings.GetArrayLength()).EnumerateArray())
                    memberships += ArrayBound(membership,"providers",max).GetArrayLength();
                if (children > max || yards > max || memberships > 4L * max) throw new JsonException("Station edge limit.");
            }
            if (state.TryGetProperty("economy", out var economy))
            {
                // P8-05 wire bounds, checked before deserialization.
                var market = ObjectProperty(economy,"subsidiaries");
                ArrayBound(market,"listed",EconomyWire.MaximumListings); ArrayBound(market,"ownedHalves",EconomyWire.MaximumListings);
                var bank = ObjectProperty(economy,"bank");
                if (ArrayBound(bank,"loans",EconomyWire.MaximumBankAssets).GetArrayLength() +
                    ArrayBound(bank,"deposits",EconomyWire.MaximumBankAssets).GetArrayLength() > EconomyWire.MaximumBankAssets)
                    throw new JsonException("Bank asset limit.");
                if (economy.TryGetProperty("stocks", out var stocks) && stocks.ValueKind == JsonValueKind.Object)
                {
                    ArrayBound(stocks,"nextEventDays",StockMarketState.EventFrequencies);
                    ArrayBound(stocks,"businesses",EconomyWire.MaximumBusinesses);
                    foreach (var company in ArrayBound(stocks,"companies",EconomyWire.MaximumCompanies).EnumerateArray())
                    { ArrayBound(company,"daily",StockMarketCompany.LogLength); ArrayBound(company,"monthly",StockMarketCompany.LogLength); }
                }
                foreach (var stadium in ArrayBound(economy,"stadiums",EconomyWire.MaximumStadiums).EnumerateArray())
                { ArrayBound(stadium,"games",StadiumState.MaximumGames); ArrayBound(stadium,"past",StadiumState.MaximumGames); }
            }
            if (state.TryGetProperty("queue",out var queue)) ArrayBound(queue,"pending",Clock.MaximumPending);
            if (state.TryGetProperty("fleet", out var fleet))
            {
                var cars = 0;
                foreach (var train in ArrayBound(fleet,"trains",StockAdmission.MaximumFleetTrains).EnumerateArray())
                    cars += ArrayBound(train,"cars",StockAdmission.MaximumFormationCars).GetArrayLength();
                if (cars > StockAdmission.MaximumFleetCars) throw new JsonException("Fleet car limit.");
                foreach (var group in ArrayBound(fleet,"groups",FleetGraph.MaximumGroups).EnumerateArray())
                    ArrayBound(group,"members",FleetGraph.MaximumGroups + StockAdmission.MaximumFleetTrains);
                foreach (var controller in ArrayBound(fleet,"controllers",FleetGraph.MaximumControllers).EnumerateArray())
                {
                    ArrayBound(controller,"harbors",8192);
                    if(controller.TryGetProperty("junctions",out _))ArrayBound(controller,"junctions",8192);
                    var rules=0;
                    foreach(var field in new[]{"harbors","junctions"})
                        if(controller.TryGetProperty(field,out var settings))
                            foreach(var setting in settings.EnumerateArray())
                                if(setting.TryGetProperty("rules",out _))rules+=ArrayBound(setting,"rules",FleetTimetable.MaximumLocationRules).GetArrayLength();
                    if(rules>FleetTimetable.MaximumControllerRules)throw new JsonException("Timetable rule limit.");
                }
                ArrayBound(ObjectProperty(state,"queue"),"pending",Clock.MaximumPending);
            }
            ArrayBound(ObjectProperty(state,"accounts"),"transactions",ProtocolIdentity.MaximumAccountTransactions);
        }
        if (terrain)
        {
            var packed = ObjectProperty(root, "packedTerrain");
            // Distinct forest definitions in one world; composed packs add 84 optional forests.
            ArrayBound(packed, "definitions", 256);
            if (!packed.TryGetProperty("occupantCount", out var count) || !count.TryGetInt32(out var n) || n < 0 || n > 2 * WorldCreationProfile.MaxCells)
                throw new JsonException("Packed occupant limit.");
        }
    }
    private static void CheckUniqueProperties(JsonElement value, ref int containers)
    {
        if ((value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) && ++containers > 1_000_000)
            throw new JsonException("Save structure limit.");
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            { if (!names.Add(property.Name)) throw new JsonException("Duplicate property."); CheckUniqueProperties(property.Value, ref containers); }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) CheckUniqueProperties(item, ref containers);
    }
}
