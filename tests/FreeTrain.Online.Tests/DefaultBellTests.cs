using System.Text;
using System.Text.Json;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// The world's default departure bell (owner request, 25 December 2026; not ExAV): an
// Owner-only shared rule rung by every platform without a bell of its own.
public partial class StationYardStopTests
{
    static DefinitionRead BellRead(DefinitionReference d)=>new(d.PackId,d.ContributionId,d.RecipeId);
    static StationProfile BellProfile=>RailwayProfiles.Bundled.Stations!;
    static DefinitionReference Standard=>BellProfile.StandardBell;
    static DefinitionReference Other=>BellProfile.Bells.First(b=>b.Reference!=Standard).Reference;
    static DefinitionReference Third=>BellProfile.Bells.Last(b=>b.Reference!=Standard).Reference;
    static SessionHost BellHost(MixedSessionState s)
    {
        var host=new SessionHost(s,"owner",TerrainProfiles.Resolve,RailwayProfiles.Resolve);
        host.RegisterParticipant(new("operator",ParticipantRole.Operator));host.RegisterParticipant(new("viewer",ParticipantRole.Observer));
        return host;
    }
    static async Task<WireMessage> Configure(SessionHost h,DefinitionReference expected,DefinitionReference bell,ParticipantContext? who=null)
    {var t=h.Enqueue(who??new("owner"),new(Guid.NewGuid().ToString(),h.WorldEpoch,new ConfigureDefaultBellCommand(BellRead(expected),BellRead(bell))));h.Pump(0);return await t;}
    static async Task<byte[]> BellSave(SessionHost h){var t=h.CaptureSave();h.Pump(0);return await t;}
    static MixedSessionState WithPlatformBell(MixedSessionState s,DefinitionReference bell,bool own)
    {
        var p=s.World.Stations!.Platforms[0];var station=Station(s);
        return PlatformProperties.Apply(s,p.Id,p.Revision,p.Name,bell,p.HostId,station.Revision,station.Revision,own);
    }

    [Theory]
    [InlineData("follows")][InlineData("ownStandard")][InlineData("ownOther")]
    public async Task The_default_bell_rings_only_where_the_platform_has_none_of_its_own(string platform)
    {
        var state=Scene(count:1);
        Assert.True(state.World.Stations!.Platforms[0].FollowsDefaultBell);
        if(platform=="ownStandard")state=WithPlatformBell(state,Standard,true);
        if(platform=="ownOther")state=WithPlatformBell(state,Third,false);
        state=Bind(state,(_,t,_)=>new(t,0));
        var (network,host,owner,peer)=BellNetwork(state);using var dispose=host;ReadBells(network,owner);ReadBells(network,peer);
        Assert.IsType<AcceptedMessage>(await Configure(host,Standard,Other,owner.Participant));
        var due=state.Clock.Capture().Pending.Single(t=>t.HandlerId.StartsWith("train/",StringComparison.Ordinal)).DueMinute;
        WireMessage[] published=[];
        for(var i=0;host.Snapshot().Tick<due;i++)published=(await BellStep(network,owner,peer,"default-"+i)).Peer;
        var expected=platform switch {"follows"=>Other,"ownStandard"=>Standard,_=>Third};
        Assert.Equal(BellRead(expected),Assert.Single(published.OfType<DepartureBellMessage>()).Bell);
        // A minute rebuilds the session state; the rule survives it.
        Assert.Equal(BellRead(Other),host.LiveSnapshot().LiveMixed!.DefaultBell);
    }

    [Fact]
    public async Task The_default_bell_is_Owner_only_fenced_saved_and_leaves_the_world_alone()
    {
        using var host=BellHost(Scene());var original=await BellSave(host);var before=host.LiveSnapshot();
        Assert.DoesNotContain("defaultBell",Encoding.UTF8.GetString(original));Assert.DoesNotContain("ownBell",Encoding.UTF8.GetString(original));
        Assert.Null(before.LiveMixed!.DefaultBell);
        foreach(var who in new ParticipantContext[]{new("operator",ParticipantRole.Operator),new("viewer",ParticipantRole.Observer)})
            Assert.Equal("notAuthorized",Assert.IsType<RejectedMessage>(await Configure(host,Standard,Other,who)).Code);
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Configure(host,Other,Third)).Code);
        Assert.Equal("invalidInput",Assert.IsType<RejectedMessage>(await Configure(host,Standard,Other with {ContributionId="missing"})).Code);
        Assert.IsType<AcceptedMessage>(await Configure(host,Standard,Standard));
        Assert.Equal(original,await BellSave(host));Assert.Equal(before.Revision,host.LiveSnapshot().Revision);

        Assert.IsType<AcceptedMessage>(await Configure(host,Standard,Other));
        var after=host.LiveSnapshot();var saved=await BellSave(host);
        Assert.Equal(before.Revision+1,after.Revision);Assert.Equal(before.LiveMixed.GeometryRevision,after.LiveMixed!.GeometryRevision);
        var patch=StateDifference.Between(before,after).MixedPatch!;
        Assert.Equal(BellRead(Other),patch.DefaultBell!.Value);Assert.Null(patch.StationGraph);Assert.Null(patch.Queue);
        Assert.Equal("staleRevision",Assert.IsType<RejectedMessage>(await Configure(host,Standard,Third)).Code);
        var reopened=SaveCodec.ReadWorld(saved,TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(Other,reopened.DefaultBell);Assert.Equal(saved,SaveCodec.Write(reopened));
        // The admission counts the whole mixed section, the new member included.
        Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(MixedWire.Read(reopened),WireJson.CreateOptions()).LongLength,MixedWire.AdmissionBytes(reopened).Mixed);

        // Back to the standard bell: the member goes away again.
        var changed=host.LiveSnapshot();Assert.IsType<AcceptedMessage>(await Configure(host,Other,Standard));
        var clear=StateDifference.Between(changed,host.LiveSnapshot()).MixedPatch!.DefaultBell;
        Assert.NotNull(clear);Assert.Null(clear.Value);
        Assert.DoesNotContain("defaultBell",Encoding.UTF8.GetString(await BellSave(host)));
    }

    [Fact]
    public async Task A_terrain_world_takes_the_default_bell_before_its_first_station_and_edits_keep_it()
    {
        var terrain=SaveCodec.ReadWorld(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Saves/terrain-v16.json")),TerrainProfiles.Resolve).Terrain!;
        using var host=new SessionHost(terrain,"owner",TerrainProfiles.Resolve,railwayResolver:RailwayProfiles.Resolve);
        Assert.IsType<AcceptedMessage>(await Configure(host,Standard,Other));
        var state=SaveCodec.ReadWorld(await BellSave(host),TerrainProfiles.Resolve,RailwayProfiles.Resolve).Mixed!;
        Assert.Equal(Other,state.DefaultBell);
        // Construction (a successor), other settings and copies carry it along.
        var built=StationBuildingConstructionTests.Build(StationBuildingConstructionTests.Empty().WithDefaultBell(Other));
        Assert.Equal(Other,built.DefaultBell);Assert.Equal(Other,built.Freeze().DefaultBell);
        Assert.Equal(Other,built.WithEconomicSettings(built.Revision,new(100_000_000_000)).DefaultBell);
        using var reference=SessionComposition.CreateReferenceHost();reference.RegisterParticipant(new("owner"));
        Assert.Equal("operationUnavailable",Assert.IsType<RejectedMessage>(await Configure(reference,Standard,Other)).Code);
    }

    [Fact]
    public void A_platform_keeps_the_standard_bell_only_as_an_explicit_choice()
    {
        var chosen=WithPlatformBell(Scene(),Standard,true);
        Assert.False(chosen.World.Stations!.Platforms[0].FollowsDefaultBell);
        var saved=SaveCodec.Write(chosen);Assert.Contains("\"ownBell\":true",Encoding.UTF8.GetString(saved));
        Assert.Equal(saved,SaveCodec.Write(Open(chosen)));
        Assert.True(WithPlatformBell(chosen,Standard,false).World.Stations!.Platforms[0].FollowsDefaultBell);
        Assert.Throws<ArgumentException>(()=>WithPlatformBell(chosen,Other,true));
    }
}
