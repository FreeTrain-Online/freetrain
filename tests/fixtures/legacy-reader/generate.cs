// P10-02 reader fixtures: one small object graph written by Mono 6.14's real BinaryFormatter
// and SoapFormatter in ExAV's save layout ("UC", a one-element BGM array, then the world).
// Controlled evidence for the inert reader's record and SOAP handling; the types are NOT
// ExAV's (the ExAV-shaped shadow types once planned for P10-02a were dropped). Regenerate:
//   mcs -r:System.Runtime.Serialization.Formatters.Soap.dll generate.cs -out:/tmp/generate.exe
//   mono /tmp/generate.exe .
using System;
using System.Collections;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Runtime.Serialization.Formatters.Soap;

namespace freetrain.contributions.sound
{
    [Serializable] public class BGMContribution { public string id = "bgm"; }
}

namespace freetrain.world
{
    [Serializable] public struct Location { public int x, y, z; public Location(int x, int y, int z) { this.x = x; this.y = y; this.z = z; } }
    [Serializable] public class Distance { public int x, y, z; public Distance(int x, int y, int z) { this.x = x; this.y = y; this.z = z; } }
    [Serializable] public class Structure { public string type = "structure"; }

    // A contribution reference written through ISerializable/SetType, as ExAV's Contribution does.
    [Serializable] public class Contribution : ISerializable
    {
        public string id;
        public Contribution(string id) { this.id = id; }
        public void GetObjectData(SerializationInfo info, StreamingContext context) { info.SetType(typeof(ReferenceImpl)); info.AddValue("id", id); }
        [Serializable] internal sealed class ReferenceImpl : IObjectReference
        {
            private string id = null;
            public object GetRealObject(StreamingContext context) { return new Contribution(id); }
        }
    }

    [Serializable] public class World : Structure
    {
        public new string type = "ワールド";
        public Distance size = new Distance(400, 600, 16);
        public int waterLevel = 4;
        public Location location = new Location(1, 2, 3);
        public object boxedLocation = new Location(7, 8, 9);
        public Location[] locations = { new Location(4, 5, 6), new Location(-1, -2, -3) };
        public byte[] heights = { 0, 1, 254, 255 };
        public int[,] grid = { { 1, 2, 3 }, { 4, 5, 6 } };
        public int[][] jagged = { new int[] { 10, 11 }, null };
        public object[] objects = new object[40];
        public string[] names = { "a", null, "", null };
        public Hashtable otherObjects = new Hashtable();
        public Contribution contribution = new Contribution("{9B087AEA-6E9C-48cd-A1F3-1B774500752E}");
        public Contribution sameContribution;
        public double ratio = 1.5;
        public float nan = float.NaN;
        public double negativeInfinity = double.NegativeInfinity;
        public char letter = 'ア';
        public decimal money = 1234.5m;
        public bool flag = true;
        public long big = -5000000000L;
        public ulong unsigned = ulong.MaxValue;
        public short small = -2;
        public sbyte tiny = -1;
        public DateTime when = new DateTime(2009, 2, 8, 0, 0, 0, DateTimeKind.Utc);
        public TimeSpan span = TimeSpan.FromMinutes(90);
        public string nothing = null;
        public World self;
    }
}

static class Generate
{
    static void Main(string[] args)
    {
        var world = new freetrain.world.World();
        world.self = world;
        world.sameContribution = world.contribution;
        world.objects[0] = world.size;
        world.objects[1] = "shared";
        world.objects[2] = 42;
        world.objects[30] = world.names;
        world.otherObjects["key"] = world.size;
        foreach (var kind in new[] { "ftgd", "ftgt" })
        {
            using (var file = File.Create(Path.Combine(args[0], "mono-graph." + kind)))
            {
                file.WriteByte((byte)'U');
                file.WriteByte((byte)'C');
                IFormatter formatter = kind == "ftgd" ? (IFormatter)new BinaryFormatter() : new SoapFormatter();
                formatter.Serialize(file, new freetrain.contributions.sound.BGMContribution[1]);
                formatter.Serialize(file, world);
            }
        }
    }
}
