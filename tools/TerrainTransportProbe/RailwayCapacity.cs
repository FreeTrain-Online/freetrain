using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Scenarios;
using FreeTrain.Online.Server;
using FreeTrain.Online.Simulation;

// P4-only instantiation of the P0-06 recipes. Every rail/support is produced by
// a gameplay handler (CapacityRailwayScene in FreeTrain.Online.Scenarios); this
// probe writes the fixture and its measurements. No train, platform, population
// or native-runtime credit.
static class RailwayCapacity
{
    public static void Run(string mode,string directory)
    {
        Directory.CreateDirectory(directory);
        var watch=Stopwatch.StartNew();
        var scene=CapacityRailwayScene.Build(mode);
        var constructedMs=watch.Elapsed.TotalMilliseconds;
        var (request,rings,networkOrigin,components,openPorts,overflowReason,session)=
            (scene.Request,scene.Rings,scene.NetworkOrigin,scene.Components,scene.OpenPorts,scene.OverflowReason,scene.Session);
        var (h,v,z)=(request.Dimensions.H,request.Dimensions.V,request.Dimensions.Z);
        var state=session.Construction;
        var samples=scene.Samples.Select(x=>x.Type=="slope"?(object)new{type=x.Type,previewMs=x.PreviewMs,applyMs=x.ApplyMs}
            :new{type=x.Type,from=x.From,to=x.To,previewMs=x.PreviewMs,applyMs=x.ApplyMs}).ToArray();
        MixedWire.ValidateAdmission(session);
        watch.Restart();var bytes=SaveCodec.Write(session);var saveMs=watch.Elapsed.TotalMilliseconds;
        File.WriteAllBytes(Path.Combine(directory,"world.json"),bytes);
        watch.Restart();var restored=SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;var readMs=watch.Elapsed.TotalMilliseconds;
        if(!bytes.SequenceEqual(SaveCodec.Write(restored)))throw new Exception("Nonexact mixed round trip.");
        var snapshot=MixedWire.Snapshot(session,1);watch.Restart();var packet=StateTransfer.Serialize(snapshot);var packetMs=watch.Elapsed.TotalMilliseconds;
        File.WriteAllBytes(Path.Combine(directory,"packet.json"),packet);
        var content=File.ReadAllBytes("src/FreeTrain.Online.Content/bundled-v2.json");
        var report=new{mode,h,v,z,rings,ringCells=scene.RingCells,networkOrigin,components,openPorts,overflowReason,
            railwayVoxels=state.World.Voxels.Length,railwayOwners=MixedWire.RailwayEntities(state.World).Length,
            terrainEntities=state.World.Terrain.Occupants.Length,transactions=state.Accounts.Transactions.Length,
            constructedMs,saveMs,readMs,packetMs,saveBytes=bytes.Length,packetBytes=packet.Length,chunks=StateTransfer.Chunks(snapshot,packet).Count(),
            saveSha256=Convert.ToHexStringLower(SHA256.HashData(bytes)),contentSha256=Convert.ToHexStringLower(SHA256.HashData(content)),
            managedRetainedBytes=GC.GetTotalMemory(true),samples,
            bindings=state.World.Voxels.Select(v=>v.Traffic?.Rail?.Definition??v.Definition).Where(d=>d!=null).Distinct(),
            limits=new{railwayVoxels=8192,accountTransactions=8192,routeCells=NormalRailway.MaximumRouteCells}};
        File.WriteAllText(Path.Combine(directory,"measurement.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions(WireJson.CreateOptions()){WriteIndented=true})+"\n");
        Console.WriteLine(JsonSerializer.Serialize(new{mode,report.railwayVoxels,report.transactions,saveMs,readMs}));
    }
    public static void Verify(string directory)
    {
        var bytes=File.ReadAllBytes(Path.Combine(directory,"world.json"));
        var state=SaveCodec.ReadWorld(bytes,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        using var report=JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"measurement.json")));
        var r=report.RootElement;var mode=r.GetProperty("mode").GetString();
        var graph=CapacityRailwayScene.ValidateGraph(state.World,r.GetProperty("rings").GetInt32(),mode is "empty" or "heavy" or "network",mode is "limit" or "voxel-edge" or "route" or "journal");
        if(!bytes.SequenceEqual(SaveCodec.Write(state)))throw new Exception("Nonexact capacity save.");
        var hash=Convert.ToHexStringLower(SHA256.HashData(bytes));
        if(hash!=r.GetProperty("saveSha256").GetString())throw new Exception("Fixture drift.");
        File.WriteAllText(Path.Combine(directory,"validation.json"),JsonSerializer.Serialize(new{mode,graph.Components,graph.OpenPorts,sha256=hash,exact=true})+"\n");
    }

}
