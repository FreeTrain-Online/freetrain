using System.Net;
using System.Text;
using System.Text.Json;
using FreeTrain.Online.Persistence;
using Xunit;

public sealed class SaveSlotTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "freetrain-slots-" + Guid.NewGuid());
    public SaveSlotTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);
    private string At(string name) => Path.Combine(directory, name);
    private static byte[] Text(string text) => Encoding.UTF8.GetBytes(text);
    private static byte[] World(string name) =>
        Text($$$"""{"saveVersion":16,"map":{"width":20,"height":30,"levels":6},"packedTerrain":{"name":"{{{name}}}"}}""");

    [Fact]
    public async Task Slots_start_empty_grow_in_order_and_stop_at_the_limit()
    {
        using var storage = new SaveStorage(directory, maximumSlots: 3);
        Assert.Empty(storage.Slots());
        Assert.Equal("slot1", await storage.WriteNew(Text("one")));
        await storage.Write("slot10", Text("ten"));
        Assert.Equal("slot11", await storage.WriteNew(Text("eleven")));
        Assert.Equal(["slot1", "slot10", "slot11"], storage.Slots());
        Assert.Equal("slotLimit", (await Assert.ThrowsAsync<InvalidOperationException>(() => storage.WriteNew(Text("more")))).Message);
        Assert.Equal("slotLimit", (await Assert.ThrowsAsync<InvalidOperationException>(() => storage.Write("slot2", Text("more")))).Message);
        // Slots in use and the checkpoint can still be written.
        await storage.Write("slot10", Text("again")); await storage.Write("checkpoint", Text("city"));
        Assert.Equal(Text("again"), storage.Read("slot10"));
        Assert.Equal(["slot1", "slot10", "slot11"], storage.Slots());
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Theory]
    [InlineData("slot0")][InlineData("slot01")][InlineData("slot-1")][InlineData("slot")][InlineData("slot1.preview")]
    [InlineData("../slot1")][InlineData("Slot1")][InlineData("slot99999999999")]
    public async Task Other_names_are_never_slots(string id)
    {
        using var storage = new SaveStorage(directory);
        await File.WriteAllTextAsync(At("slot01.json"), "x"); await File.WriteAllTextAsync(At("slot1.preview.json"), "x");
        Assert.Throws<InvalidDataException>(() => storage.Read(id));
        await Assert.ThrowsAsync<InvalidDataException>(() => storage.Write(id, Text("x")));
        Assert.Empty(storage.Slots());
    }

    [Fact]
    public async Task Slots_are_compressed_and_plain_ones_from_before_are_read_until_saved_over()
    {
        var save = Text(new string('a', 100_000));
        File.WriteAllBytes(At("slot2.json"), save);
        using var storage = new SaveStorage(directory);
        Assert.Equal(["slot2"], storage.Slots()); Assert.Equal(save, storage.Read("slot2"));
        await storage.Write("slot2", save);
        Assert.False(File.Exists(At("slot2.json")));
        Assert.True(new FileInfo(At("slot2.json.gz")).Length < 1000);
        Assert.Equal(save, storage.Read("slot2")); Assert.Equal(save, TestWorlds.ReadSlot(directory, "slot2"));
        await storage.Write("checkpoint", save);
        Assert.Equal(save, File.ReadAllBytes(At("checkpoint.json")));
        // A plain file put back later counts, and is still one slot.
        File.WriteAllText(At("slot2.json"), "older city"); File.SetLastWriteTimeUtc(At("slot2.json"), DateTime.UtcNow.AddMinutes(1));
        Assert.Equal(["slot2"], storage.Slots()); Assert.Equal(Text("older city"), storage.Read("slot2"));
    }

    [Fact]
    public async Task A_deleted_slot_is_gone_in_both_forms_and_makes_room()
    {
        using var storage = new SaveStorage(directory, maximumSlots: 2);
        await storage.WriteNew(World("First")); await storage.WriteNew(World("Second")); await storage.Write("checkpoint", World("City"));
        File.WriteAllBytes(At("slot1.json"), World("Older"));
        Assert.NotNull(storage.Describe("slot1", true).Preview);
        await storage.Delete("slot1");
        Assert.Equal(["slot2"], storage.Slots()); Assert.Null(storage.Describe("slot1", true).Preview);
        Assert.Empty(Directory.GetFiles(directory, "slot1.*"));
        await Assert.ThrowsAsync<FileNotFoundException>(() => storage.Delete("slot1"));
        foreach (var id in new[] { "checkpoint", "slot02", "../slot2" }) await Assert.ThrowsAsync<InvalidDataException>(() => storage.Delete(id));
        Assert.True(storage.Exists("checkpoint"));
        // The new one still goes to the end; the free number before it stays free.
        Assert.Equal("slot3", await storage.WriteNew(World("Third")));
        Assert.Equal(["slot2", "slot3"], storage.Slots());
    }

    [Fact]
    public async Task Damaged_slots_are_refused_and_have_no_preview()
    {
        using var storage = new SaveStorage(directory);
        await storage.Write("slot1", World("Whole"));
        var packed = File.ReadAllBytes(At("slot1.json.gz"));
        void Refused(byte[] bytes, string? code = null)
        {
            File.WriteAllBytes(At("slot1.json.gz"), bytes);
            var error = Assert.Throws<InvalidDataException>(() => storage.Read("slot1"));
            if (code != null) Assert.Equal(code, error.Message);
            var (updatedAt, preview) = storage.Describe("slot1", true);
            Assert.NotNull(updatedAt); Assert.Null(preview);
        }
        Refused([]); Refused(packed[..10]); Refused(packed[..^12]);
        Refused([.. packed[..^4], 5, 0, 0, 0]); // More content than its size says.
        Refused([.. packed[..^4], 1, 0, 0, 16], "saveTooLarge"); // One byte over 256 MiB, before anything is unpacked.
    }

    [Fact]
    public async Task A_preview_follows_its_slot()
    {
        using var storage = new SaveStorage(directory);
        await storage.Write("slot1", World("First")); Assert.Equal("First", storage.Describe("slot1", true).Preview?.Name);
        await storage.Write("slot1", World("Second")); Assert.Equal("Second", storage.Describe("slot1", true).Preview?.Name);
    }

    [Fact]
    public async Task The_list_starts_with_the_checkpoint_and_new_slots_are_added_at_its_end()
    {
        await using var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true);
        var epoch = (await server.Bootstrap()).WorldEpoch;
        async Task<(string Id, bool Exists)[]> List()
        {
            using var list = JsonDocument.Parse(await server.Http.GetStringAsync("/api/saves"));
            return list.RootElement.EnumerateArray().Select(s => (s.GetProperty("id").GetString()!, s.GetProperty("exists").GetBoolean())).ToArray();
        }
        Assert.Equal("checkpoint", Assert.Single(await List()).Id);
        Assert.Contains($"\"maximumSlots\":{SaveStorage.DefaultMaximumSlots}", await server.Http.GetStringAsync("/api/saves/status"));
        var stale = await server.Http.PostAsync($"/api/saves/new?expectedWorldEpoch={epoch + 1}", null);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Contains("staleEpoch", await stale.Content.ReadAsStringAsync());
        for (var i = 1; i <= SaveStorage.DefaultMaximumSlots; i++)
        {
            var saved = await server.Http.PostAsync($"/api/saves/new?expectedWorldEpoch={epoch}", null);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Contains($"\"id\":\"slot{i}\"", await saved.Content.ReadAsStringAsync());
        }
        Assert.True((await server.Http.PostAsync($"/api/saves/slot1/save?expectedWorldEpoch={epoch}", null)).IsSuccessStatusCode);
        var full = await server.Http.PostAsync($"/api/saves/new?expectedWorldEpoch={epoch}", null);
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode); Assert.Contains("slotLimit", await full.Content.ReadAsStringAsync());
        Assert.Equal(Enumerable.Range(1, SaveStorage.DefaultMaximumSlots).Select(i => $"slot{i}"), (await List()).Skip(1).Select(s => s.Id));
        Assert.All((await List()).Skip(1), s => Assert.True(s.Exists));
        async Task<HttpStatusCode> Delete(string id, long expected) =>
            (await server.Http.PostAsync($"/api/saves/{id}/delete?expectedWorldEpoch={expected}", null)).StatusCode;
        Assert.Equal(HttpStatusCode.Conflict, await Delete("slot5", epoch + 1));
        Assert.Equal(HttpStatusCode.BadRequest, await Delete("checkpoint", epoch));
        Assert.Equal(HttpStatusCode.OK, await Delete("slot5", epoch));
        Assert.Equal(HttpStatusCode.NotFound, await Delete("slot5", epoch));
        Assert.DoesNotContain(await List(), s => s.Id == "slot5");
        Assert.Equal(HttpStatusCode.OK, (await server.Http.PostAsync($"/api/saves/new?expectedWorldEpoch={epoch}", null)).StatusCode);
        Assert.Equal($"slot{SaveStorage.DefaultMaximumSlots + 1}", (await List())[^1].Id);
    }

    [Fact]
    public async Task A_refused_save_says_what_is_wrong_with_it()
    {
        await using var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true);
        var epoch = (await server.Bootstrap()).WorldEpoch;
        var save = await server.Http.GetStringAsync("/api/saves/download");
        async Task<(string? Code, string? Detail)> Validate(string text)
        {
            var response = await server.Http.PostAsync($"/api/saves/validate?expectedWorldEpoch={epoch}", new StringContent(text));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (body.RootElement.GetProperty("code").GetString(), body.RootElement.GetProperty("detail").GetString());
        }
        var broken = await Validate("{broken");
        Assert.Equal("invalidSave", broken.Code); Assert.Contains("LineNumber: 0", broken.Detail);
        var unfinished = await Validate(save[..(save.Length / 2)]);
        Assert.Equal("invalidSave", unfinished.Code); Assert.NotNull(unfinished.Detail);
        // A bare code or an exception without words is no reason.
        Assert.Equal(("invalidSave", null), await Validate("[]"));
        Assert.Equal(("incompatibleSave", null), await Validate("""{"saveVersion":1}"""));
    }

    [Fact]
    public async Task A_stored_save_is_downloaded_as_written_and_not_the_running_game()
    {
        await using var server = await NetworkTests.Harness.Start(saveDirectory: directory, canonical: true);
        await server.Bootstrap();
        var stored = World("Stored elsewhere"); // Not loadable here, but its owner can still take it out.
        await File.WriteAllBytesAsync(At("slot3.json"), stored);
        var response = await server.Http.GetAsync("/api/saves/slot3/download");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("freetrain-online-slot3.json", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Equal(stored, await response.Content.ReadAsByteArrayAsync());
        Assert.NotEqual(stored, await server.Http.GetByteArrayAsync("/api/saves/download"));
        var missing = await server.Http.GetAsync("/api/saves/slot4/download");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode); Assert.Contains("missingSave", await missing.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await server.Http.GetAsync("/api/saves/slot03/download")).StatusCode);
    }
}
