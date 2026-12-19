using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

// Data-only consumers of the already prepared catalog. Reads typed population records
// directly (with compatibility fallback for legacy declaration trees in unit tests).
public static class PopulationBindings
{
    public static FrozenDictionary<string, Population> Build(PreparedContentCatalog catalog) => Build(catalog.Definitions);

    public static FrozenDictionary<string, Population> Build(IEnumerable<PreparedDefinition> definitions)
    {
        var map = new Dictionary<string, Population>(StringComparer.Ordinal);
        foreach (var d in definitions)
        {
            if (d.Declaration.TryGetProperty("population", out var typedPop) && typedPop.ValueKind == JsonValueKind.Object)
            {
                map[d.Id] = ParseTyped(typedPop);
            }
            else if (d.Declaration.TryGetProperty("children", out _))
            {
                var node = Children(d.Declaration).SingleOrDefault(n => Tag(n) == "population");
                if (node.ValueKind != JsonValueKind.Undefined)
                    map[d.Id] = Parse(node);
            }
        }
        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }

    public static Population ParseTyped(JsonElement e)
    {
        var count = 0;
        var result = Read(e, 0);
        result.Validate();
        return result;
        Population Read(JsonElement node, int depth)
        {
            if (depth > 16 || ++count > 256 || node.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Invalid typed population record.");
            var kind = node.GetProperty("kind").GetString() ?? throw new ArgumentException("Missing population kind.");
            if (kind == "CombinationPopulation")
            {
                var kids = node.TryGetProperty("children", out var ch) && ch.ValueKind == JsonValueKind.Array
                    ? ch.EnumerateArray().Select(n => Read(n, depth + 1)).ToImmutableArray()
                    : ImmutableArray<Population>.Empty;
                return new(kind, Children: kids);
            }
            if (kind == "StadiumPopulation") return new(kind, Base: 10, Entering: 10);
            if (kind != "ConstantPopulation" && !Population.ConcreteKinds.Contains(kind))
                throw new ArgumentException("Unsupported population kind: " + kind);
            return new(kind, node.TryGetProperty("base", out var b) ? b.GetInt32() : 0);
        }
    }

    public static Population Parse(JsonElement node)
    {
        var count = 0;
        var result = Read(node, 0);
        result.Validate();
        return result;
        Population Read(JsonElement e, int depth)
        {
            if (depth > 16 || ++count > 256 || Tag(e) != "population") throw new ArgumentException("Invalid population declaration.");
            var children = Children(e).ToArray();
            var name = children.Single(n => Tag(n) == "class").GetProperty("attributes").GetProperty("name").GetString()!;
            var kind = name.StartsWith("freetrain.contributions.population.", StringComparison.Ordinal)
                ? name["freetrain.contributions.population.".Length..]
                : name == "freetrain.world.soccerstadium.PopulationImpl" ? "StadiumPopulation" : throw new ArgumentException("Unsupported population implementation.");
            if (kind == "CombinationPopulation") return new(kind, Children: children.Where(n => Tag(n) == "population").Select(n => Read(n, depth + 1)).ToImmutableArray());
            if (kind == "StadiumPopulation") return new(kind, Base: 10, Entering: 10);
            if (kind != "ConstantPopulation" && !Population.ConcreteKinds.Contains(kind)) throw new ArgumentException("Unsupported manifest population.");
            return new(kind, int.Parse(children.Single(n => Tag(n) == "base").GetProperty("text").GetString()!, CultureInfo.InvariantCulture));
        }
    }
    private static IEnumerable<JsonElement> Children(JsonElement e) => e.GetProperty("children").EnumerateArray();
    private static string? Tag(JsonElement e) => e.GetProperty("tag").GetString();
}
