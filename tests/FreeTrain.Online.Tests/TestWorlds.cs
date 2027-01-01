using System.IO.Compression;
using FreeTrain.Online.Persistence;
using FreeTrain.Online.Server;
using Xunit;

internal static class TestWorlds
{
    // Integration tests replace this world or exercise transport/storage behavior.
    // StartupWorldTests separately covers production defaults and water variants.
    public static StartupWorldOptions SmallStartup() => new()
    {
        Width = 32,
        Height = 32,
        Seed = 42,
        Water = StartupWater.Dry,
        Hills = 0,
        TreesPercent = 0
    };

    // A slot file as the server wrote it, read without SaveStorage.
    public static byte[] ReadSlot(string directory, string id)
    {
        using var file = File.OpenRead(Path.Combine(directory, id + ".json.gz"));
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var bytes = new MemoryStream(); gzip.CopyTo(bytes);
        return bytes.ToArray();
    }

    // A checkpoint for other packs is a configuration error: startup stops and keeps the file.
    // Then does what the operator would, and takes the file out of the way.
    public static void StartupKeepsThenRemoveCheckpoint(string directory, string reason)
    {
        var path = Path.Combine(directory, "checkpoint.json");
        var bytes = File.ReadAllBytes(path);
        using (var storage = new SaveStorage(directory))
            Assert.Contains(reason, Assert.Throws<InvalidOperationException>(() => new NetworkSession(new(), storage, startupWorld: SmallStartup())).Message);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        File.Delete(path);
    }

    // A checkpoint from other versions of the loaded packs loads as the game it holds when all of its content is available.
    public static void StartupLoadsThenRemoveCheckpoint(string directory, byte[] expected)
    {
        using (var storage = new SaveStorage(directory))
        {
            var session = new NetworkSession(new(), storage, startupWorld: SmallStartup());
            Assert.Null(session.StartupSaveError);
            var capture = session.CaptureSave(); session.Tick(DateTimeOffset.UtcNow);
            Assert.Equal(expected, capture.GetAwaiter().GetResult());
        }
        File.Delete(Path.Combine(directory, "checkpoint.json"));
    }
}
