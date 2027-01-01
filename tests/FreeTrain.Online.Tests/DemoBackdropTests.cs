using System.Text.Json;
using FreeTrain.Online.Server;
using Xunit;

namespace FreeTrain.Online.Tests;

public sealed class DemoBackdropTests
{
    [Fact]
    public void BundledDefaultShowcaseLoadsWithVisualProjectionAndRecordedTrainMotion()
    {
        var registry = DemoBackdropRegistry.Load(new DemoBackdropsOptions { MotionMinutes = 120 });
        Assert.Single(registry.Manifest.Entries);
        var entry = registry.Manifest.Entries[0];
        Assert.Equal("default", entry.Id);
        Assert.Equal("spring", entry.Season);
        Assert.False(entry.Night);
        Assert.Equal(64, entry.Sha256.Length);
        Assert.NotEmpty(entry.Camera.Waypoints);

        var raw = registry.ReadPayload(entry.Sha256, [], out var encoding);
        Assert.NotNull(raw);
        Assert.Null(encoding);

        var br = registry.ReadPayload(entry.Sha256, ["br, gzip"], out var brEncoding);
        Assert.NotNull(br);
        Assert.Equal("br", brEncoding);
        Assert.True(br!.Length < raw!.Length);

        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        var liveMixed = root.GetProperty("snapshot").GetProperty("liveMixed");
        Assert.False(liveMixed.TryGetProperty("accounts", out _));
        Assert.False(liveMixed.GetProperty("city").TryGetProperty("heat", out _));

        var motion = root.GetProperty("motion");
        Assert.Equal(120, motion.GetProperty("durationMinutes").GetInt32());
        Assert.True(motion.GetProperty("steps").GetArrayLength() > 0);
    }

    [Fact]
    public void ConfiguredConfigPathSupportsMultipleMapsCustomWaypointsAndRejectsOptionalPacks()
    {
        var defaultSave = DemoBackdropRegistry.LocateDefaultShowcaseSave();
        Assert.NotNull(defaultSave);

        var dir = Path.Combine(Path.GetTempPath(), "fto-demo-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // Create a save copy whose requiredPacks names an optional pack (must be rejected).
            byte[] rawSave;
            using (var fs = File.OpenRead(defaultSave!))
            using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionMode.Decompress))
            using (var ms = new MemoryStream())
            {
                gz.CopyTo(ms);
                rawSave = ms.ToArray();
            }
            var optionalSaveText = System.Text.Encoding.UTF8.GetString(rawSave)
                .Replace("\"requiredPacks\":[", "\"requiredPacks\":[{\"id\":\"optional.extra.pack\",\"version\":\"1\"},");
            var optionalPath = Path.Combine(dir, "optional-pack-save.json");
            File.WriteAllText(optionalPath, optionalSaveText);

            var configPath = Path.Combine(dir, "demo.json");
            File.WriteAllText(configPath, JsonSerializer.Serialize(new
            {
                enabled = true,
                motionMinutes = 60,
                entries = new object[]
                {
                    new
                    {
                        id = "night-tour",
                        savePath = defaultSave,
                        season = "winter",
                        night = true,
                        camera = new
                        {
                            speed = 3.0,
                            loop = "cycle",
                            waypoints = new[]
                            {
                                new { x = 20.0, y = 30.0, z = 0.0, zoom = 1.25, dwellMs = 500 },
                                new { x = 40.0, y = 40.0, z = 0.0, zoom = 1.0, dwellMs = 500 },
                            }
                        }
                    },
                    new
                    {
                        id = "rejected-optional",
                        savePath = optionalPath,
                    },
                }
            }));

            var registry = DemoBackdropRegistry.Load(new DemoBackdropsOptions { ConfigPath = configPath });
            Assert.Single(registry.Manifest.Entries);
            var entry = registry.Manifest.Entries[0];
            Assert.Equal("night-tour", entry.Id);
            Assert.Equal("winter", entry.Season);
            Assert.True(entry.Night);
            Assert.Equal(3.0, entry.Camera.Speed);
            Assert.Equal("cycle", entry.Camera.Loop);
            Assert.Equal(2, entry.Camera.Waypoints.Length);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void DisabledOptionProducesEmptyManifest()
    {
        var registry = DemoBackdropRegistry.Load(new DemoBackdropsOptions { Enabled = false });
        Assert.Empty(registry.Manifest.Entries);
    }
}
