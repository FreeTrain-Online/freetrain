using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-03: the adapted legacy world. See doc/parity/parity-legacy-import-profiles.md.

/// <summary>The in-scope save profiles: ExAV (OWNER-IMPORT-D6), and FreeTrain and FreeTrain Ex, which both build
/// FreeTrain.Core 1.0.* with the same layouts.</summary>
public enum LegacyProfileId { Exav04, Exav06, Exav21112, FreeTrain10 }

/// <summary>The profile a save was identified as: the FreeTrain.Core version plus layout
/// signatures (IMPORT-F02), and the encoding read from its content (IMPORT-F03).</summary>
public sealed record LegacyProfile(LegacyProfileId Id, string Name, string CoreVersion, LegacySaveEncoding Encoding)
{
    public static string NameOf(LegacyProfileId id) => id switch
    {
        LegacyProfileId.Exav04 => "exav-0.4",
        LegacyProfileId.Exav06 => "exav-0.6",
        LegacyProfileId.FreeTrain10 => "freetrain-1.0",
        _ => LegacyProfileTable.StableProfile,
    };
}

public enum LegacyAdaptationKind
{
    /// <summary>A stable member the source layout lacks, given its CLR default as ExAV's load does.</summary>
    MemberDefaulted,
    /// <summary>A stable member the source layout lacks, rebuilt as ExAV's [OnDeserialized] repair does.</summary>
    MemberRepaired,
    /// <summary>An older member the stable layout no longer has; ExAV ignores it.</summary>
    MemberDropped,
    /// <summary>A primitive member widened to the stable type, as reflection does on load.</summary>
    MemberWidened,
    /// <summary>The profile has no measured layout for this type; a reviewed layout of another
    /// profile was accepted.</summary>
    UnmeasuredLayout,
    /// <summary>No stable layout is known for this type; it is kept as written.</summary>
    NoStableLayout,
    /// <summary>The type is unknown to the profile table (for example plugin code the samples do
    /// not hold); it is kept as written and left to P10-04, which omits unknown placed types.</summary>
    UnknownType,
    /// <summary>The file extension would make ExAV pick the other formatter (IMPORT-F03); the
    /// port reads the content.</summary>
    FormatterFromContent,
}

/// <summary>One adaptation, aggregated per type and member; <see cref="Count"/> is the number
/// of objects it applied to.</summary>
public sealed record LegacyAdaptation(LegacyAdaptationKind Kind, string TypeName, string? Member, int Count, string? Detail = null);

/// <summary>What normalizing the encoding did. SOAP counts are zero for binary saves.</summary>
public sealed record LegacyNormalization(int StringsInlined, int EnumsInlined, int SoapScalarsTyped, int SoapStructsTyped,
    int SoapUntypedScalarsKept, int SoapUntypedStructsKept, int SyntheticObjects);

/// <summary>A legacy save identified, normalized and lifted to the stable 2.1.1.12 layout.
/// <para><see cref="World"/> holds the source object IDs and offsets. Every class has the stable
/// member order of its type; strings and enums are inline values; SOAP scalars are typed from
/// the declared member types; libraries are numbered by sorted name, so the binary and SOAP
/// saves of one world adapt to equal graphs. Objects the repairs add have IDs above every source
/// ID. The BGM graph is normalized only: P10-04 drops it (IMPORT-F06).</para></summary>
public sealed class LegacyWorld
{
    public LegacyProfile Profile { get; }
    public LegacySaveDocument Source { get; }
    /// <summary>The lower-case file extension given to the importer, or null. A label only.</summary>
    public string? FileExtension { get; }
    public LegacyGraph Bgm { get; }
    public LegacyGraph World { get; }
    public IReadOnlyList<LegacyAdaptation> Adaptations { get; }
    public LegacyNormalization Normalization { get; }
    internal LegacyWorld(LegacyProfile profile, LegacySaveDocument source, string? extension, LegacyGraph bgm, LegacyGraph world,
        IReadOnlyList<LegacyAdaptation> adaptations, LegacyNormalization normalization)
    {
        Profile = profile; Source = source; FileExtension = extension; Bgm = bgm; World = world;
        Adaptations = adaptations; Normalization = normalization;
    }

    public LegacyClass WorldRoot => (LegacyClass)World.Root;

    /// <summary>A text form of a graph that ignores object IDs, offsets and encoding: objects
    /// are numbered breadth first from the root, in written member order, one line each. Two saves of one world
    /// give equal text (P10-03 gate).</summary>
    public static IReadOnlyList<string> CanonicalLines(LegacyGraph graph)
    {
        var numbers = new Dictionary<int, int>();
        var order = new List<int>();
        void Visit(LegacyValue value)
        {
            if (value.Kind == LegacyValueKind.Reference && !numbers.ContainsKey(value.ReferenceId))
            {
                numbers[value.ReferenceId] = numbers.Count;
                order.Add(value.ReferenceId);
            }
        }
        Visit(LegacyValue.Reference(graph.RootId));
        var lines = new List<string>();
        // A node's references are numbered when it is printed, so numbering depends only on the
        // graph's shape.
        var printed = 0;
        while (printed < order.Count)
        {
            var id = order[printed++];
            var node = graph.Objects[id];
            var line = new StringBuilder();
            switch (node)
            {
                case LegacyClass c:
                    line.Append("class ").Append(Quote(c.TypeName)).Append(' ').Append(Library(graph, c.LibraryId));
                    foreach (var m in c.Members)
                    {
                        Visit(m.Value);
                        line.Append(' ').Append(Quote(m.Name)).Append('=').Append(Format(m.Value, numbers));
                    }
                    break;
                case LegacyArray a:
                    line.Append("array ").Append(a.ElementType).Append(' ').Append(a.ElementInfo.Primitive).Append(' ')
                        .Append(Quote(a.ElementInfo.ClassName ?? "")).Append(' ').Append(Library(graph, a.ElementInfo.LibraryId))
                        .Append(" [").Append(string.Join(",", a.Lengths)).Append("] [").Append(string.Join(",", a.LowerBounds)).Append(']');
                    if (a.PrimitiveData is { } data) line.Append(" data ").Append(data.Length).Append(' ').Append(Convert.ToHexStringLower(SHA256.HashData(data)));
                    foreach (var (index, value) in a.Values.OrderBy(p => p.Key))
                    {
                        Visit(value);
                        line.Append(' ').Append(index).Append('=').Append(Format(value, numbers));
                    }
                    break;
                case LegacyString s:
                    line.Append("string ").Append(Quote(s.Value));
                    break;
            }
            lines.Add($"#{numbers[id]} {line}");
        }
        var unreachable = graph.Objects.Count - order.Count;
        if (unreachable != 0) lines.Add($"unreachable {unreachable}");
        return lines;
    }

    public static string CanonicalSha256(LegacyGraph graph) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", CanonicalLines(graph)))));

    private static string Library(LegacyGraph graph, int? id) => id is null ? "~" : Quote(graph.Libraries[id.Value]);
    private static string Quote(string text) => $"{Encoding.UTF8.GetByteCount(text)}:{text}";

    private static string Format(LegacyValue value, Dictionary<int, int> numbers) => value.Kind switch
    {
        LegacyValueKind.Null => "~",
        LegacyValueKind.Reference => "#" + numbers[value.ReferenceId].ToString(CultureInfo.InvariantCulture),
        LegacyValueKind.Enum => $"e:{Quote(value.Text!)}:{value.Bits:x}",
        LegacyValueKind.Text when value.PrimitiveType == LegacyPrimitiveType.String => "s:" + Quote(value.Text!),
        LegacyValueKind.Text => "u:" + Quote(value.Text!),
        _ when value.Text is not null => $"t:{value.PrimitiveType}:{Quote(value.Text)}",
        _ => $"p:{value.PrimitiveType}:{value.Bits:x}",
    };
}
