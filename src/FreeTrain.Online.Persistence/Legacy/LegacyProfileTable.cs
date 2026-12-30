using System.Text.Json;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-03: the generated profile table (legacy-profiles.json, embedded as "LegacyProfiles").
// tools/legacy-import/review-legacy-profiles.py measures it from the real ExAV samples and the pinned
// source; see doc/parity/parity-legacy-import-profiles.md. Type names are data: nothing here
// loads or activates a CLR type.

/// <summary>A layout member kind: Class and SystemClass are one kind, because NRBF records a
/// member's class from the first instance written.</summary>
internal enum LegacyMemberKind { Primitive, String, Object, Class, ObjectArray, StringArray, PrimitiveArray }

/// <summary>One member of a reviewed layout. <see cref="ClassName"/> is the class NRBF recorded
/// for a Class member, or null when the samples disagree (a runtime type, not a declared one).</summary>
internal sealed record LegacyLayoutMember(string Name, LegacyMemberKind Kind, LegacyPrimitiveType Primitive, string? ClassName)
{
    public bool SameShape(LegacyLayoutMember other) => Name == other.Name && Kind == other.Kind && Primitive == other.Primitive;
}

/// <summary>One measured (or source-derived) layout of a type and the profiles it belongs to.</summary>
internal sealed record LegacyLayoutVariant(string TypeName, IReadOnlyList<string> Profiles, string Evidence, IReadOnlyList<LegacyLayoutMember> Members)
{
    public bool IsStable => Profiles.Contains(LegacyProfileTable.StableProfile);
    public bool SameShape(IReadOnlyList<LegacyLayoutMember> members) =>
        members.Count == Members.Count && members.Zip(Members).All(p => p.First.SameShape(p.Second));
    public bool SameNames(IReadOnlyList<string> names) => names.Count == Members.Count && names.Zip(Members).All(p => p.First == p.Second.Name);
    public override string ToString() => $"{TypeName} [{string.Join(", ", Profiles)}]";
}

internal sealed record LegacyTypeLayouts(string Name, string? Assembly, IReadOnlyList<LegacyLayoutVariant> Variants)
{
    public LegacyLayoutVariant? Stable => Variants.FirstOrDefault(v => v.IsStable);
}

internal sealed record LegacyEnumDeclaration(string Name, LegacyPrimitiveType Underlying, bool Flags, IReadOnlyList<(string Name, long Value)> Members);

/// <summary>An ISerializable layout whose member list varies per instance (fixed members, then
/// repeated groups such as DelegateSerializationHolder's target{i}/method{i}).</summary>
internal sealed record LegacyVariableLayout(IReadOnlyList<LegacyLayoutMember> Fixed, IReadOnlyList<LegacyLayoutMember> Repeated)
{
    public bool Fits(IReadOnlyList<string> names, IReadOnlyList<LegacyMemberKind>? kinds)
    {
        var rest = names.Count - Fixed.Count;
        if (rest < Repeated.Count || rest % Repeated.Count != 0) return false;
        for (var i = 0; i < names.Count; i++)
        {
            var expected = i < Fixed.Count ? Fixed[i] : Repeated[(i - Fixed.Count) % Repeated.Count];
            var name = i < Fixed.Count ? expected.Name : expected.Name.Replace("{i}", ((i - Fixed.Count) / Repeated.Count).ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (names[i] != name || (kinds is not null && kinds[i] != expected.Kind)) return false;
        }
        return true;
    }
}

internal sealed class LegacyProfileTable
{
    public const string StableProfile = "exav-2.1.1.12";
    public IReadOnlyDictionary<string, LegacyTypeLayouts> Layouts { get; }
    public IReadOnlyDictionary<string, LegacyVariableLayout> VariableLayouts { get; }
    public IReadOnlyDictionary<string, LegacyEnumDeclaration> Enums { get; }
    public string WorldType { get; }
    public string BgmElement { get; }
    public IReadOnlyDictionary<string, IReadOnlySet<string>> WorldMembers { get; }
    public IReadOnlySet<string> OtherObjectKeys { get; }
    public IReadOnlySet<string> OtherObjectValues { get; }
    /// <summary>The reviewed rules as the generator wrote them (type → member → rule), which
    /// <see cref="LegacyLayoutAdapters"/> must mirror.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<(string Member, string Rule)>> AdapterRules { get; }

    private static readonly Lazy<LegacyProfileTable> Embedded = new(Load);
    public static LegacyProfileTable Default => Embedded.Value;

    private static LegacyProfileTable Load()
    {
        using var stream = typeof(LegacyProfileTable).Assembly.GetManifestResourceStream("LegacyProfiles")
            ?? throw new InvalidOperationException("LegacyProfiles resource missing");
        using var json = JsonDocument.Parse(stream);
        return new LegacyProfileTable(json.RootElement);
    }

    private LegacyProfileTable(JsonElement root)
    {
        var layouts = new Dictionary<string, LegacyTypeLayouts>(StringComparer.Ordinal);
        foreach (var type in root.GetProperty("layouts").EnumerateObject())
        {
            var variants = type.Value.GetProperty("variants").EnumerateArray().Select(v => new LegacyLayoutVariant(type.Name,
                v.GetProperty("profiles").EnumerateArray().Select(p => p.GetString()!).ToArray(),
                v.GetProperty("evidence").GetString()!,
                v.GetProperty("members").EnumerateArray().Select(Member).ToArray())).ToArray();
            var assembly = type.Value.GetProperty("assembly");
            layouts[type.Name] = new(type.Name, assembly.ValueKind == JsonValueKind.Null ? null : assembly.GetString(), variants);
        }
        Layouts = layouts;
        VariableLayouts = root.GetProperty("variableLayouts").EnumerateObject().ToDictionary(p => p.Name, p => new LegacyVariableLayout(
            p.Value.GetProperty("fixed").EnumerateArray().Select(Member).ToArray(),
            p.Value.GetProperty("repeated").EnumerateArray().Select(Member).ToArray()), StringComparer.Ordinal);
        Enums = root.GetProperty("enums").EnumerateObject().ToDictionary(p => p.Name, p => new LegacyEnumDeclaration(p.Name,
            (LegacyPrimitiveType)p.Value.GetProperty("underlying").GetInt32(), p.Value.GetProperty("flags").GetBoolean(),
            p.Value.GetProperty("members").EnumerateArray().Select(m => (m[0].GetString()!, m[1].GetInt64())).ToArray()), StringComparer.Ordinal);
        var roots = root.GetProperty("rootTypes");
        WorldType = roots.GetProperty("world").GetString()!;
        BgmElement = roots.GetProperty("bgmElement").GetString()!;
        WorldMembers = roots.GetProperty("worldMembers").EnumerateObject().ToDictionary(p => p.Name,
            p => (IReadOnlySet<string>)p.Value.EnumerateArray().Select(t => t.GetString()!).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        OtherObjectKeys = roots.GetProperty("otherObjectsKeys").EnumerateArray().Select(t => t.GetString()!).ToHashSet(StringComparer.Ordinal);
        OtherObjectValues = roots.GetProperty("otherObjectsValues").EnumerateArray().Select(t => t.GetString()!).ToHashSet(StringComparer.Ordinal);
        AdapterRules = root.GetProperty("adapterRules").EnumerateObject().ToDictionary(p => p.Name,
            p => (IReadOnlyList<(string, string)>)p.Value.EnumerateArray().Select(r => (r.GetProperty("member").GetString()!, r.GetProperty("rule").GetString()!)).ToArray(),
            StringComparer.Ordinal);
    }

    private static LegacyLayoutMember Member(JsonElement m)
    {
        var kind = m[1].GetString() switch
        {
            "p" => LegacyMemberKind.Primitive, "string" => LegacyMemberKind.String, "object" => LegacyMemberKind.Object,
            "class" => LegacyMemberKind.Class, "object[]" => LegacyMemberKind.ObjectArray, "string[]" => LegacyMemberKind.StringArray,
            "p[]" => LegacyMemberKind.PrimitiveArray, var other => throw new InvalidOperationException("layout kind " + other),
        };
        var primitive = kind is LegacyMemberKind.Primitive or LegacyMemberKind.PrimitiveArray ? (LegacyPrimitiveType)m[2].GetInt32() : LegacyPrimitiveType.None;
        var className = kind == LegacyMemberKind.Class && m[2].GetString() is var c && c != "*" ? c : null;
        return new(m[0].GetString()!, kind, primitive, className);
    }

    /// <summary>The member kind NRBF metadata gives a member.</summary>
    public static LegacyMemberKind Kind(LegacyBinaryType type) => type switch
    {
        LegacyBinaryType.Primitive => LegacyMemberKind.Primitive,
        LegacyBinaryType.String => LegacyMemberKind.String,
        LegacyBinaryType.Object => LegacyMemberKind.Object,
        LegacyBinaryType.SystemClass or LegacyBinaryType.Class => LegacyMemberKind.Class,
        LegacyBinaryType.ObjectArray => LegacyMemberKind.ObjectArray,
        LegacyBinaryType.StringArray => LegacyMemberKind.StringArray,
        _ => LegacyMemberKind.PrimitiveArray,
    };
}
