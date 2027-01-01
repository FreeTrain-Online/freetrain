using System.Globalization;

namespace FreeTrain.Online.Persistence.Legacy;

/// <summary>P10-03: identifies an ExAV save's profile, normalizes its encoding and lifts it to
/// the stable 2.1.1.12 layout (see doc/parity/parity-legacy-import-profiles.md).
/// <para>The profile is the FreeTrain.Core version confirmed by layout signatures: every class
/// whose type the profile table knows must have a reviewed layout of that profile
/// (IMPORT-F02; plugin assembly versions are never a key). Root-level state must be of known
/// types; any other unknown type is kept for P10-04, which omits unknown placed objects.
/// Rejections are <see cref="LegacySaveFormatException"/>s with a stable code, the byte
/// offset (and SOAP line and column) of the object concerned and its type.</para></summary>
public static class LegacyImport
{
    /// <summary>FreeTrain.Core is missing or of a version that is not imported.</summary>
    public const string UnknownProfile = "unknownProfile";
    /// <summary>ExAV ALPHA3 (FreeTrain.Core 3.x, the .ftgd3 format).</summary>
    public const string Alpha3Unsupported = "alpha3SaveUnsupported";
    /// <summary>A root, World member or World.otherObjects entry of an unknown type.</summary>
    public const string UnknownRootType = "unknownRootType";
    /// <summary>A known type whose layout matches no reviewed variant.</summary>
    public const string UnknownLayout = "unknownLayout";
    /// <summary>A known type with another profile's layout where this profile's is measured.</summary>
    public const string LayoutProfileMismatch = "layoutProfileMismatch";
    /// <summary>SOAP text or an inline value whose declared type is not known.</summary>
    public const string UntypedSoapValue = "untypedSoapValue";
    /// <summary>SOAP enum text that names no member of the pinned declaration.</summary>
    public const string InvalidSoapEnum = "invalidSoapEnum";

    /// <summary>Reads and adapts a save. <paramref name="fileName"/> only labels the result.</summary>
    public static LegacyWorld Read(byte[] data, string? fileName = null, LegacyReadLimits? limits = null) =>
        Adapt(LegacySaveReader.Read(data, limits), fileName);

    /// <inheritdoc cref="LegacySaveReader.Read(Stream, LegacyReadLimits?)"/>
    public static LegacyWorld Read(Stream stream, string? fileName = null, LegacyReadLimits? limits = null) =>
        Adapt(LegacySaveReader.Read(stream, limits), fileName);

    public static LegacyWorld Adapt(LegacySaveDocument document, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var log = new AdaptationLog();
        var profile = DetectProfile(document, LegacyProfileTable.Default);
        var table = LegacyProfileTable.For(profile.Id);
        CheckBgmRoot(document.Bgm, table);
        var extension = fileName is null ? null : Path.GetExtension(fileName);
        if (extension is not null && (extension == ".ftgd") != (document.Encoding == LegacySaveEncoding.Binary))
            // ExAV picks BinaryFormatter for exactly ".ftgd" and SoapFormatter otherwise, so this
            // file fails in ExAV (IMPORT-F03). The port reads the content instead.
            log.Add(LegacyAdaptationKind.FormatterFromContent, "file", null,
                $"ExAV would read {extension} with {(extension == ".ftgd" ? "BinaryFormatter" : "SoapFormatter")}; the content is {document.Encoding}");
        var counters = new Counters();
        var world = new GraphAdapter(document.World, document.Encoding, profile, table, log, counters).Run(checkRoot: true);
        var bgm = new GraphAdapter(document.Bgm, document.Encoding, profile, table, log, counters).Run(checkRoot: false);
        return new LegacyWorld(profile, document, extension?.ToLowerInvariant(), bgm, world, log.Entries(), counters.Result());
    }

    private static LegacySaveFormatException Error(string code, LegacyNode at, string detail) =>
        new(code, at.Offset, at.Line, at.Column, detail);

    private static LegacyProfile DetectProfile(LegacySaveDocument document, LegacyProfileTable table)
    {
        var graph = document.World;
        if (graph.Root is not LegacyClass root || root.TypeName != table.WorldType)
            throw Error(UnknownRootType, graph.Root, $"the second graph's root is {Describe(graph, LegacyValue.Reference(graph.RootId))}, not {table.WorldType}");
        var assembly = root.LibraryId is int id ? graph.Libraries[id] : "";
        var parts = assembly.Split(',', StringSplitOptions.TrimEntries);
        var version = parts.FirstOrDefault(p => p.StartsWith("Version=", StringComparison.Ordinal))?["Version=".Length..];
        if (parts[0] != "FreeTrain.Core" || version is null || !Version.TryParse(version, out var v))
            throw Error(UnknownProfile, root, $"the World type is not from FreeTrain.Core ({assembly})");
        LegacyProfileId? profile = (v.Major, v.Minor) switch
        {
            (0, 4) => LegacyProfileId.Exav04,
            (0, 6) => LegacyProfileId.Exav06,
            _ when v == new Version(2, 1, 1, 12) => LegacyProfileId.Exav21112,
            // FreeTrain and FreeTrain Ex both build FreeTrain.Core 1.0.* (automatic build numbers); ExAV
            // Release1.0 is exactly 1.0.1.0. The core version cannot tell FreeTrain from Ex.
            (1, 0) when v != new Version(1, 0, 1, 0) => LegacyProfileId.FreeTrain10,
            _ => null,
        };
        if (profile is not null) return new(profile.Value, LegacyProfile.NameOf(profile.Value), version, document.Encoding);
        if (v.Major == 3)
            throw Error(Alpha3Unsupported, root,
                $"ExAV ALPHA3 save (FreeTrain.Core {version}, the .ftgd3 format) is not an import profile (OWNER-IMPORT-D6)");
        throw Error(UnknownProfile, root,
            $"FreeTrain.Core {version} is not an import profile; ExAV 0.4.*, 0.6.* and 2.1.1.12 (OWNER-IMPORT-D6) and FreeTrain or FreeTrain Ex 1.0.* are");
    }

    private static void CheckBgmRoot(LegacyGraph bgm, LegacyProfileTable table)
    {
        // Graph 1 is the current BGM, a BGMContribution[1] (World.save); P10-04 drops it (IMPORT-F06).
        if (bgm.Root is not LegacyArray { ElementType: LegacyBinaryType.Class, Lengths: [1] } array || array.ElementInfo.ClassName != table.BgmElement)
            throw Error(UnknownRootType, bgm.Root, $"the first graph's root is {Describe(bgm, LegacyValue.Reference(bgm.RootId))}, not {table.BgmElement}[1]");
    }

    /// <summary>A value's type as the root-type table names it.</summary>
    internal static string Describe(LegacyGraph graph, LegacyValue value) => Describe(graph.Objects, value);

    private static string Describe(IReadOnlyDictionary<int, LegacyNode> objects, LegacyValue value) => value.Kind switch
    {
        LegacyValueKind.Null => "null",
        LegacyValueKind.Reference => objects[value.ReferenceId] switch
        {
            LegacyClass c => c.TypeName.Length == 0 ? "an inline value" : c.TypeName,
            LegacyArray => "array",
            _ => "string",
        },
        LegacyValueKind.Text when value.PrimitiveType == LegacyPrimitiveType.String => "string",
        _ => "primitive",
    };

    private sealed class Counters
    {
        public int Strings, Enums, Typed, Structs, UntypedScalars, UntypedStructs, Synthetic;
        public LegacyNormalization Result() => new(Strings, Enums, Typed, Structs, UntypedScalars, UntypedStructs, Synthetic);
    }

    private sealed class AdaptationLog
    {
        private readonly Dictionary<(LegacyAdaptationKind, string, string?, string?), int> counts = new();
        public void Add(LegacyAdaptationKind kind, string type, string? member, string? detail = null) =>
            counts[(kind, type, member, detail)] = counts.GetValueOrDefault((kind, type, member, detail)) + 1;
        public IReadOnlyList<LegacyAdaptation> Entries() => counts
            .Select(p => new LegacyAdaptation(p.Key.Item1, p.Key.Item2, p.Key.Item3, p.Value, p.Key.Item4))
            .OrderBy(a => a.Kind).ThenBy(a => a.TypeName, StringComparer.Ordinal).ThenBy(a => a.Member, StringComparer.Ordinal)
            .ThenBy(a => a.Detail, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Adapts one graph: layout signatures, root-level types (World graph), SOAP struct
    /// and scalar typing, inline strings and enums, the layout adapters and library numbering.</summary>
    private sealed class GraphAdapter(LegacyGraph graph, LegacySaveEncoding encoding, LegacyProfile profile,
        LegacyProfileTable table, AdaptationLog log, Counters counters)
    {
        private readonly Dictionary<int, LegacyNode> nodes = new(graph.Objects);
        private readonly Dictionary<int, LegacyLayoutVariant> variants = new();
        private readonly Dictionary<int, string> libraries = new(graph.Libraries);
        private int nextSynthetic = Math.Max(0, graph.Objects.Keys.DefaultIfEmpty(0).Max()) + 1;

        public LegacyGraph Run(bool checkRoot)
        {
            MatchLayouts();
            if (encoding == LegacySaveEncoding.Soap) TypeInlineStructs();
            if (checkRoot) CheckRootTypes();
            var result = new Dictionary<int, LegacyNode>();
            foreach (var (id, node) in nodes)
            {
                switch (node)
                {
                    case LegacyString:
                        break;
                    case LegacyClass c when IsEnum(c):
                        break;
                    case LegacyClass c:
                        result[id] = Class(id, c);
                        break;
                    case LegacyArray a:
                        result[id] = Array(a);
                        break;
                }
            }
            foreach (var (id, node) in synthetic) result[id] = node;
            return Renumber(result);
        }

        // ------------------------------------------------------------ layout signatures

        private readonly Dictionary<string, LegacyLayoutVariant> binaryVariants = new(StringComparer.Ordinal);
        private readonly Dictionary<(string, string), LegacyLayoutVariant?> soapVariants = new();

        private void MatchLayouts()
        {
            if (encoding == LegacySaveEncoding.Binary)
            {
                foreach (var (declaringId, layout) in graph.ClassLayouts.OrderBy(p => p.Key))
                {
                    var at = graph.Objects[declaringId];
                    var kinds = layout.MemberTypes.Select(LegacyProfileTable.Kind).ToArray();
                    if (table.VariableLayouts.TryGetValue(layout.Name, out var variable))
                    {
                        if (!variable.Fits(layout.MemberNames, kinds)) throw Error(UnknownLayout, at, $"{layout.Name}: members outside the reviewed pattern");
                        continue;
                    }
                    if (!table.Layouts.TryGetValue(layout.Name, out var known)) continue;
                    var members = layout.MemberNames.Select((n, i) => new LegacyLayoutMember(n, kinds[i],
                        kinds[i] is LegacyMemberKind.Primitive or LegacyMemberKind.PrimitiveArray ? layout.MemberInfo[i].Primitive : LegacyPrimitiveType.None, null)).ToArray();
                    var variant = known.Variants.FirstOrDefault(v => v.SameShape(members))
                        ?? throw Error(UnknownLayout, at, $"{layout.Name}: the layout matches no reviewed variant");
                    if (binaryVariants.TryGetValue(layout.Name, out var previous) && previous != variant)
                        throw Error(UnknownLayout, at, $"{layout.Name}: two different layouts in one graph");
                    binaryVariants[layout.Name] = variant;
                }
            }
            foreach (var (id, node) in graph.Objects.OrderBy(p => p.Key))
                if (node is LegacyClass c && c.TypeName.Length > 0) Match(id, c);
        }

        /// <summary>Assigns <paramref name="c"/> its variant and checks it against the profile.</summary>
        private void Match(int id, LegacyClass c)
        {
            // Enum layouts (value__) are checked through the binary metadata; the values are inlined.
            if (IsEnum(c)) return;
            if (table.VariableLayouts.TryGetValue(c.TypeName, out var variable))
            {
                if (encoding == LegacySaveEncoding.Soap && !variable.Fits(c.Members.Select(m => m.Name).ToArray(), null))
                    throw Error(UnknownLayout, c, $"{c.TypeName}: members outside the reviewed pattern");
                return;
            }
            if (!table.Layouts.TryGetValue(c.TypeName, out var known))
            {
                log.Add(LegacyAdaptationKind.UnknownType, c.TypeName, null);
                return;
            }
            LegacyLayoutVariant? variant;
            if (encoding == LegacySaveEncoding.Binary) variant = binaryVariants.GetValueOrDefault(c.TypeName);
            else
            {
                // SOAP has no layouts: match the member names. Variants that differ only in member
                // types (MountainVoxel.treePrice) are told apart by the profile.
                var names = c.Members.Select(m => m.Name).ToArray();
                var key = (c.TypeName, string.Join('\n', names));
                if (!soapVariants.TryGetValue(key, out variant))
                {
                    var candidates = known.Variants.Where(v => v.SameNames(names)).ToArray();
                    variant = candidates.FirstOrDefault(v => v.Profiles.Contains(profile.Name))
                        ?? (candidates.Length == 1 ? candidates[0] : candidates.FirstOrDefault(v => v.IsStable) ?? candidates.FirstOrDefault());
                    soapVariants[key] = variant;
                }
            }
            if (variant is null) throw Error(UnknownLayout, c, $"{c.TypeName}: the layout matches no reviewed variant");
            if (!variant.Profiles.Contains(profile.Name))
            {
                var measured = known.Variants.FirstOrDefault(v => v.Profiles.Contains(profile.Name));
                if (measured is not null)
                    throw Error(LayoutProfileMismatch, c,
                        $"{c.TypeName}: the layout of {string.Join(", ", variant.Profiles)}, not the measured {profile.Name} layout");
                log.Add(LegacyAdaptationKind.UnmeasuredLayout, c.TypeName, null, $"{profile.Name} unmeasured; accepted the {string.Join(", ", variant.Profiles)} layout");
            }
            if (known.Stable is null) log.Add(LegacyAdaptationKind.NoStableLayout, c.TypeName, null);
            variants[id] = variant;
        }

        // ------------------------------------------------------------ root-level types

        private void CheckRootTypes()
        {
            var root = (LegacyClass)nodes[graph.RootId];
            foreach (var m in root.Members)
            {
                var type = Describe(nodes, m.Value);
                if (type != "null" && !(table.WorldMembers.TryGetValue(m.Name, out var allowed) && allowed.Contains(type)))
                    throw Error(UnknownRootType, At(m.Value, root), $"World.{m.Name} holds {type}");
            }
            if (root.Values("otherObjects").FirstOrDefault() is { Kind: LegacyValueKind.Reference } otherObjects &&
                nodes[otherObjects.ReferenceId] is LegacyClass hashtable)
            {
                CheckEntries(hashtable, "Keys", table.OtherObjectKeys);
                // FreeTrain Ex plugins of its time stored their own objects here (the block signals'
                // BlockAreaHolder); P10-04 omits those it does not know.
                if (profile.Id != LegacyProfileId.FreeTrain10) CheckEntries(hashtable, "Values", table.OtherObjectValues);
            }
        }

        private void CheckEntries(LegacyClass hashtable, string member, IReadOnlySet<string> allowed)
        {
            if (hashtable.Values(member).FirstOrDefault() is not { Kind: LegacyValueKind.Reference } reference ||
                nodes[reference.ReferenceId] is not LegacyArray array) return;
            foreach (var (index, value) in array.Values.OrderBy(p => p.Key))
            {
                var type = Describe(nodes, value);
                if (type != "null" && !allowed.Contains(type))
                    throw Error(UnknownRootType, At(value, array), $"World.otherObjects {member}[{index}] holds {type}");
            }
        }

        private LegacyNode At(LegacyValue value, LegacyNode fallback) =>
            value.Kind == LegacyValueKind.Reference ? nodes[value.ReferenceId] : fallback;

        // ------------------------------------------------------------ SOAP normalization

        /// <summary>SOAP writes structs inline without a type: give each the class its declared
        /// member has in the reviewed layout (NRBF records value types exactly).</summary>
        private void TypeInlineStructs()
        {
            var pending = new Queue<int>(variants.Keys.Order());
            while (pending.Count > 0)
            {
                var id = pending.Dequeue();
                var owner = (LegacyClass)nodes[id];
                var variant = variants[id];
                for (var i = 0; i < owner.Members.Count; i++)
                {
                    if (owner.Members[i].Value is not { Kind: LegacyValueKind.Reference } value ||
                        nodes[value.ReferenceId] is not LegacyClass { TypeName.Length: 0 } inline) continue;
                    var declared = variant.Members[i];
                    if (declared.Kind != LegacyMemberKind.Class || declared.ClassName is null)
                        throw Error(UntypedSoapValue, inline, $"{owner.TypeName}.{declared.Name}: an inline value where no struct type is declared");
                    var typed = new LegacyClass(declared.ClassName, Library(table.Layouts.GetValueOrDefault(declared.ClassName)?.Assembly),
                        inline.Members.ToArray(), inline.Offset, inline.Line, inline.Column);
                    nodes[value.ReferenceId] = typed;
                    counters.Structs++;
                    Match(value.ReferenceId, typed);
                    if (variants.ContainsKey(value.ReferenceId)) pending.Enqueue(value.ReferenceId);
                }
            }
            counters.UntypedStructs += nodes.Values.Count(n => n is LegacyClass { TypeName.Length: 0 });
        }

        private int? Library(string? assembly)
        {
            if (assembly is null) return null;
            foreach (var (id, name) in libraries)
                if (name.Split(',')[0].Trim() == assembly) return id;
            var added = libraries.Keys.DefaultIfEmpty(0).Max() + 1;
            libraries[added] = assembly;
            return added;
        }

        private LegacyValue Normalize(LegacyValue value, LegacyLayoutMember? declared, LegacyClass? owner, LegacyNode at)
        {
            switch (value.Kind)
            {
                case LegacyValueKind.Reference:
                    switch (graph.Objects[value.ReferenceId])
                    {
                        case LegacyString s:
                            counters.Strings++;
                            return LegacyValue.InlineString(s.Value);
                        case LegacyClass c when IsEnum(c):
                            counters.Enums++;
                            return EnumValue(c);
                    }
                    return value;
                case LegacyValueKind.Text when value.PrimitiveType == LegacyPrimitiveType.None:
                    if (declared is null)
                    {
                        counters.UntypedScalars++;
                        return value;
                    }
                    counters.Typed++;
                    switch (declared.Kind)
                    {
                        case LegacyMemberKind.Primitive:
                            if (LegacySoapReader.TryParsePrimitive(declared.Primitive, value.Text!, out var typed)) return typed;
                            throw Error(UntypedSoapValue, at, $"{owner!.TypeName}.{declared.Name}: '{Clip(value.Text!)}' is not {declared.Primitive}");
                        case LegacyMemberKind.String:
                            return LegacyValue.InlineString(value.Text!);
                        case LegacyMemberKind.Class when declared.ClassName is not null && table.Enums.ContainsKey(declared.ClassName):
                            return ParseEnum(declared.ClassName, value.Text!, at);
                    }
                    throw Error(UntypedSoapValue, at, $"{owner!.TypeName}.{declared.Name}: text for a {declared.Kind} member");
                default:
                    return value;
            }
        }

        private static bool IsEnum(LegacyClass c) => c.TypeName.Length > 0 && c.Members is [{ Name: "value__" }];

        private LegacyValue EnumValue(LegacyClass c)
        {
            var value = c.Members[0].Value;
            if (value.Kind == LegacyValueKind.Primitive && value.Text is null) return LegacyValue.Enum(c.TypeName, value.PrimitiveType, value.Bits);
            if (value.Kind == LegacyValueKind.Text) return ParseEnum(c.TypeName, value.Text!, c);
            throw Error(InvalidSoapEnum, c, $"{c.TypeName}: value__ is {value}");
        }

        /// <summary>SoapFormatter writes <c>Enum.ToString()</c>: a member name, comma-separated
        /// names for a [Flags] combination, or the number for an undeclared value.</summary>
        private LegacyValue ParseEnum(string type, string text, LegacyNode at)
        {
            if (!table.Enums.TryGetValue(type, out var declaration))
                throw Error(InvalidSoapEnum, at, $"{type}: no pinned declaration for '{Clip(text)}'");
            long number = 0;
            var trimmed = text.Trim();
            if (!long.TryParse(trimmed, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number))
            {
                var names = trimmed.Split(',', StringSplitOptions.TrimEntries);
                if (names.Length > 1 && !declaration.Flags) throw Error(InvalidSoapEnum, at, $"{type}: '{Clip(text)}' combines members of a non-[Flags] enum");
                foreach (var name in names)
                {
                    var member = declaration.Members.FirstOrDefault(m => m.Name == name);
                    if (member.Name is null) throw Error(InvalidSoapEnum, at, $"{type}: '{Clip(name)}' is not a member");
                    number |= member.Value;
                }
            }
            var mask = declaration.Underlying switch
            {
                LegacyPrimitiveType.Byte or LegacyPrimitiveType.SByte => 0xFFUL,
                LegacyPrimitiveType.Int16 or LegacyPrimitiveType.UInt16 => 0xFFFFUL,
                LegacyPrimitiveType.Int32 or LegacyPrimitiveType.UInt32 => 0xFFFF_FFFFUL,
                _ => ulong.MaxValue,
            };
            return LegacyValue.Enum(type, declaration.Underlying, (ulong)number & mask);
        }

        private static string Clip(string text) => text.Length > 40 ? text[..40] : text;

        // ------------------------------------------------------------ classes and adapters

        private LegacyClass Class(int id, LegacyClass c)
        {
            var variant = variants.GetValueOrDefault(id);
            var members = new LegacyMember[c.Members.Count];
            for (var i = 0; i < members.Length; i++)
                members[i] = new(c.Members[i].Name, Normalize(c.Members[i].Value, variant?.Members[i], c, nodes[id]));
            var stable = variant is null ? null : table.Layouts[c.TypeName].Stable;
            if (stable is not null && variant != stable) members = Lift(id, c, variant!, stable, members);
            return new LegacyClass(c.TypeName, c.LibraryId, members, c.Offset, c.Line, c.Column);
        }

        private readonly Dictionary<int, LegacyNode> synthetic = new();
        private readonly HashSet<(string, LegacyLayoutVariant)> checkedRules = new();

        /// <summary>Rebuilds the members of one object in the stable order with the explicit rules.</summary>
        private LegacyMember[] Lift(int id, LegacyClass c, LegacyLayoutVariant from, LegacyLayoutVariant to, LegacyMember[] values)
        {
            if (!table.Rules.TryGetValue(c.TypeName, out var rules))
                throw new InvalidOperationException($"No adapter for {from} → {to}");
            if (checkedRules.Add((c.TypeName, from))) LegacyLayoutAdapters.Verify(table.Rules, c.TypeName, from, to);
            var rule = rules.ToDictionary(r => r.Member, r => r.Rule, StringComparer.Ordinal);
            var source = LegacyLayoutAdapters.Slots(from.Members);
            var result = new List<LegacyMember>(to.Members.Count);
            foreach (var (slot, index) in LegacyLayoutAdapters.Slots(to.Members))
            {
                var member = to.Members[index];
                if (source.TryGetValue(slot, out var at))
                {
                    var value = values[at].Value;
                    if (from.Members[at].Primitive != member.Primitive)
                    {
                        // Int32 → Int64 (MountainVoxel.treePrice), as reflection widens on load.
                        value = LegacyValue.Primitive(member.Primitive, (ulong)(long)(int)(uint)value.Bits);
                        log.Add(LegacyAdaptationKind.MemberWidened, c.TypeName, member.Name, $"{from.Members[at].Primitive} → {member.Primitive}");
                    }
                    result.Add(new(member.Name, value));
                }
                else if (rule[member.Name] == LegacyLayoutAdapters.Rule.Repair)
                {
                    result.Add(new(member.Name, Repair(id, c, member.Name)));
                    log.Add(LegacyAdaptationKind.MemberRepaired, c.TypeName, member.Name);
                }
                else
                {
                    result.Add(new(member.Name, Default(member)));
                    log.Add(LegacyAdaptationKind.MemberDefaulted, c.TypeName, member.Name);
                }
            }
            var target = LegacyLayoutAdapters.Slots(to.Members);
            foreach (var (slot, index) in LegacyLayoutAdapters.Slots(from.Members))
                if (!target.ContainsKey(slot)) log.Add(LegacyAdaptationKind.MemberDropped, c.TypeName, from.Members[index].Name);
            return result.ToArray();
        }

        /// <summary>The CLR default of a member stable ExAV finds missing.</summary>
        private LegacyValue Default(LegacyLayoutMember member) => member.Kind switch
        {
            LegacyMemberKind.Primitive => LegacyValue.Primitive(member.Primitive, 0),
            LegacyMemberKind.Class when member.ClassName is not null && table.Enums.TryGetValue(member.ClassName, out var e) =>
                LegacyValue.Enum(member.ClassName, e.Underlying, 0),
            _ => LegacyValue.Null,
        };

        /// <summary>The two [OnDeserialized] repairs of TransactionHistory (IMPORT-F10), and moving FreeTrain 1.0's
        /// PopulatedStructure+stationListener to StadiumStructure.specialstationListener.</summary>
        private LegacyValue Repair(int ownerId, LegacyClass owner, string member)
        {
            if (owner.TypeName == "freetrain.world.soccerstadium.StadiumStructure" && member == "specialstationListener")
                return owner.Values("PopulatedStructure+stationListener").FirstOrDefault();
            var id = nextSynthetic++;
            counters.Synthetic++;
            if (LegacyLayoutAdapters.RecorderArrays.TryGetValue(member, out var length))
                synthetic[id] = new LegacyArray([length], [0], LegacyBinaryType.Primitive, new LegacyTypeInfo(LegacyPrimitiveType.Int64, null, null),
                    length, new byte[length * sizeof(long)], null, owner.Offset, owner.Line, owner.Column);
            else if (LegacyLayoutAdapters.HistorySummaries.TryGetValue(member, out var type) &&
                     table.Layouts[type].Stable?.Members is [{ Name: "history", Kind: LegacyMemberKind.Class }])
                synthetic[id] = new LegacyClass(type, owner.LibraryId, [new("history", LegacyValue.Reference(ownerId))], owner.Offset, owner.Line, owner.Column);
            else throw new InvalidOperationException($"No repair for {owner.TypeName}.{member}");
            return LegacyValue.Reference(id);
        }

        private LegacyArray Array(LegacyArray a)
        {
            Dictionary<long, LegacyValue>? values = null;
            if (a.PrimitiveData is null)
            {
                values = new Dictionary<long, LegacyValue>(a.Values.Count);
                foreach (var (index, value) in a.Values) values[index] = Normalize(value, null, null, a);
            }
            return new LegacyArray(a.Lengths.ToArray(), a.LowerBounds.ToArray(), a.ElementType, a.ElementInfo, a.Count,
                a.PrimitiveData, values, a.Offset, a.Line, a.Column);
        }

        /// <summary>Libraries in use, numbered by sorted name (the encodings number them differently).</summary>
        private LegacyGraph Renumber(Dictionary<int, LegacyNode> objects)
        {
            var used = new HashSet<int>();
            foreach (var node in objects.Values)
            {
                if (node is LegacyClass { LibraryId: int c }) used.Add(c);
                if (node is LegacyArray { ElementInfo.LibraryId: int a }) used.Add(a);
            }
            var names = used.Select(i => libraries[i]).Distinct().Order(StringComparer.Ordinal).ToArray();
            var ids = names.Select((n, i) => (n, i + 1)).ToDictionary(p => p.n, p => p.Item2, StringComparer.Ordinal);
            int? Map(int? id) => id is int i ? ids[libraries[i]] : null;
            var renumbered = new Dictionary<int, LegacyNode>(objects.Count);
            foreach (var (id, node) in objects)
                renumbered[id] = node switch
                {
                    LegacyClass c => new LegacyClass(c.TypeName, Map(c.LibraryId), c.Members.ToArray(), c.Offset, c.Line, c.Column),
                    LegacyArray a => new LegacyArray(a.Lengths.ToArray(), a.LowerBounds.ToArray(), a.ElementType, a.ElementInfo with { LibraryId = Map(a.ElementInfo.LibraryId) },
                        a.Count, a.PrimitiveData, a.PrimitiveData is null ? a.Values.ToDictionary() : null, a.Offset, a.Line, a.Column),
                    _ => node,
                };
            return new LegacyGraph(graph.Offset, graph.EndOffset, graph.RootId, renumbered,
                ids.ToDictionary(p => p.Value, p => p.Key), new Dictionary<int, LegacyClassLayout>(), renumbered.Count);
        }
    }
}
