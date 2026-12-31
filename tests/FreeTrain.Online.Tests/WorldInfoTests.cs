using System.Text;
using FreeTrain.Online.Content;
using FreeTrain.Online.Contracts;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using FreeTrain.Online.Session;
using FreeTrain.Online.Simulation;
using Xunit;

namespace FreeTrain.Online.Tests;

// The world's name, author and description (owner request, 31 December 2026; ExAV saves the name only).
public class WorldInfoTests
{
    static byte[] Saved(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Saves", name));
    static SaveCodec.LoadedWorld Open(byte[] save) => SaveCodec.ReadWorld(save, TerrainProfiles.Resolve, RailwayProfiles.Resolve);
    static TerrainWorld Ground(SaveCodec.LoadedWorld world) => world.Mixed?.World.Terrain ?? world.Terrain!.World;
    static SessionHost Host(SaveCodec.LoadedWorld world)
    {
        var host = world.Mixed is {} mixed ? new SessionHost(mixed, "owner", TerrainProfiles.Resolve, RailwayProfiles.Resolve)
            : new SessionHost(world.Terrain!, "owner", TerrainProfiles.Resolve, railwayResolver: RailwayProfiles.Resolve);
        host.RegisterParticipant(new("operator", ParticipantRole.Operator)); host.RegisterParticipant(new("viewer", ParticipantRole.Observer));
        return host;
    }
    static async Task<string?> Configure(SessionHost host, WorldInfoRead expected, WorldInfoRead info, ParticipantContext? who = null)
    {
        var sent = host.Enqueue(who ?? new("owner"), new(Guid.NewGuid().ToString(), host.WorldEpoch, new ConfigureWorldInfoCommand(expected, info)));
        host.Pump(0);
        return await sent is RejectedMessage rejected ? rejected.Code : null;
    }
    static async Task<byte[]> Save(SessionHost host) { var save = host.CaptureSave(); host.Pump(0); return await save; }

    [Theory]
    [InlineData("terrain-v16.json")][InlineData("mixed-v16.json")]
    public async Task The_Owner_renames_a_world_and_nothing_else_of_it_changes(string file)
    {
        var world = Open(Saved(file)); var original = TerrainWire.Info(Ground(world).Info);
        using var host = Host(world); var untouched = await Save(host); var before = host.LiveSnapshot();
        Assert.Null(original.Author); Assert.Null(original.Description);
        WorldInfoRead next = new("  堀竹鉄道 ", " operator-1", "First\r\nSecond\n "), stored = new("堀竹鉄道", "operator-1", "First\nSecond");

        foreach (var who in new ParticipantContext[] { new("operator", ParticipantRole.Operator), new("viewer", ParticipantRole.Observer) })
            Assert.Equal("notAuthorized", await Configure(host, original, next, who));
        Assert.Equal("staleRevision", await Configure(host, original with { Author = "someone" }, next));
        foreach (var bad in new WorldInfoRead[] { new("a\nb"), new(new string('x', 129)), new("a", "b\tc"), new("a", new string('x', 129)),
            new("a", null, "b\0"), new("a", null, new string('x', 2001)) })
            Assert.Equal("invalidInput", await Configure(host, original, bad));
        Assert.Null(await Configure(host, original, original));
        Assert.Equal(untouched, await Save(host)); Assert.Equal(before.Revision, host.LiveSnapshot().Revision);

        Assert.Null(await Configure(host, original, next));
        var after = host.LiveSnapshot(); var delta = StateDifference.Between(before, after);
        Assert.Equal(before.Revision + 1, after.Revision);
        Assert.Equal(before.Terrain!.GeometryRevision, after.Terrain!.GeometryRevision);
        Assert.Equal(stored, delta.Terrain!.Info); Assert.Empty(delta.Terrain.Cells); Assert.Empty(delta.Terrain.Occupants); Assert.Empty(delta.Entities!);

        // It is saved, and a later publication does not repeat it.
        var saved = await Save(host); var reopened = Open(saved);
        Assert.Equal(new WorldInfo(stored.Name, stored.Author, stored.Description), Ground(reopened).Info);
        Assert.Equal(saved, reopened.Mixed is {} mixed ? SaveCodec.Write(mixed) : SaveCodec.Write(reopened.Terrain!));
        var step = host.Enqueue(new("owner"), new("step", host.WorldEpoch, new StepCommand())); host.Pump(1); await step;
        Assert.Null(StateDifference.Between(after, host.LiveSnapshot()).Terrain!.Info);
        Assert.Equal(stored, TerrainWire.Info(Ground(Open(await Save(host))).Info));

        // Clearing removes the members, so the save is as small as before.
        Assert.Null(await Configure(host, stored, original with { Author = "  ", Description = "\n" }));
        Assert.DoesNotContain("\"author\"", Encoding.UTF8.GetString(await Save(host)));
    }

    [Fact]
    public void Terrain_edits_and_new_railways_keep_the_information()
    {
        var info = new WorldInfo("世界", "作者", "説明");
        var terrain = Ground(Open(Saved("terrain-v16.json"))).WithInfo(info);
        var edited = terrain.Replace(terrain.Revision, terrain.Cells, terrain.WaterLevel, terrain.Spatial.Capture(), terrain.Occupants);
        Assert.Equal(info, edited.Info);
        var state = StationBuildingConstructionTests.Empty().WithInfo(info);
        var built = StationBuildingConstructionTests.Build(state);
        Assert.Equal(info, built.World.Terrain.Info); Assert.Equal(info, built.Freeze().World.Terrain.Info);
    }

    [Fact]
    public async Task A_reference_world_has_no_information_and_a_startup_world_no_name()
    {
        using var reference = SessionComposition.CreateReferenceHost(); reference.RegisterParticipant(new("owner"));
        Assert.Equal("operationUnavailable", await Configure(reference, new(""), new("Name")));
        Assert.Equal("", new StartupWorldOptions().Request(42).Name);
    }

    [Fact]
    public void A_slot_preview_shows_the_author_and_description()
    {
        var state = Open(Saved("terrain-v16.json")).Terrain!; state.SetInfo(new("世界", "作者", "1\n2"));
        using var stream = new MemoryStream(SaveCodec.Write(state));
        var preview = SavePreview.Read(stream)!;
        Assert.Equal(("世界", "作者", "1\n2"), (preview.Name, preview.Author, preview.Description));
    }
}
