using System.Text.Json;

namespace FreeTrain.Online.Persistence.Legacy;

// P10-05: contribution resolution. Every contribution reference the P10-04 model read, and every
// station listener's population ID, gets one outcome against the installed catalog (the bundled
// set plus the enabled packs), in tiers:
//   1. exact: the catalog registers the ID, or the ID that replaced it;
//   2. generated: a GenericStructure child {parent}-{color}:{sprite} whose parent is installed and
//      whose indexes are within the parent's recipe, including a legacy ID aliased to a child;
//   3. default bell: a departure bell only (OWNER-IMPORT-D1);
//   4. omitted: P10-06 applies the family cascade.
// ExAV aborts the load on the first unresolved ID (IMPORT-F01); visiting every reference first is
// the OWNER-IMPORT-FALLBACK port addition. Nothing here changes the model. The identity index
// names each ID for the report (D2). See doc/parity/parity-legacy-import-resolution.md.

/// <summary>The children <c>GenericStructureContribution.loadSprites</c> registers: one per color
/// (<c>spriteType</c>/<c>colorVariation</c>, one when there is none) and sprite node
/// (<c>picture</c>/<c>sprite</c>/<c>pictures</c>/<c>sprites</c>).</summary>
public sealed record LegacyGeneratedRecipe(int Colors, int Sprites)
{
    public const string GenericStructureType = "GenericStructure";

    /// <summary>The recipe of a prepared GenericStructure row: its selector fields (<c>colors</c>,
    /// <c>sprites</c>) as the C# loader prepares them, else a legacy raw declaration.</summary>
    public static LegacyGeneratedRecipe FromRow(JsonElement row) =>
        row.TryGetProperty("colors", out var colors) && row.TryGetProperty("sprites", out var sprites)
            ? new(colors.GetInt32(), sprites.GetInt32())
            : FromDeclaration(row.GetProperty("declaration"));

    /// <summary>The recipe of a prepared declaration (<c>{tag, attributes, text, children}</c>).</summary>
    public static LegacyGeneratedRecipe FromDeclaration(JsonElement declaration)
    {
        var tags = declaration.GetProperty("children").EnumerateArray().Select(c => c.GetProperty("tag").GetString()).ToArray();
        return new(Math.Max(1, tags.Count(t => t is "spriteType" or "colorVariation")), tags.Count(t => t is "picture" or "sprite" or "pictures" or "sprites"));
    }
}

/// <summary>An installed contribution: its ID, prepared type and pack. <see cref="Recipe"/> is set
/// for a GenericStructure parent.</summary>
public sealed record LegacyCatalogEntry(string Id, string Type, string PackId, LegacyGeneratedRecipe? Recipe = null);

/// <summary>The contribution IDs the server can provide: the bundled catalog and every enabled pack.</summary>
public sealed class LegacyContributionCatalog
{
    private readonly Dictionary<string, LegacyCatalogEntry> entries;

    private LegacyContributionCatalog(Dictionary<string, LegacyCatalogEntry> entries) => this.entries = entries;

    public int Count => entries.Count;

    public static LegacyContributionCatalog Create(IEnumerable<LegacyCatalogEntry> entries)
    {
        var map = new Dictionary<string, LegacyCatalogEntry>(StringComparer.Ordinal);
        foreach (var entry in entries)
            if (!map.TryAdd(entry.Id, entry))
                throw new InvalidDataException($"Contribution collision {entry.Id}: {map[entry.Id].PackId} and {entry.PackId}.");
        return new(map);
    }

    /// <summary>Contributions and factories from a pack's prepared <c>catalog.json</c> or <c>rules.json</c>,
    /// including the recipe of each GenericStructure. Prepared children are contributions of their own,
    /// so a saved child ID resolves exactly; the parent's recipe stays the generated-tier fallback.</summary>
    public static IEnumerable<LegacyCatalogEntry> FromCatalog(string packId, JsonElement catalog)
    {
        foreach (var field in new[] { "contributions", "factories" })
        foreach (var definition in catalog.TryGetProperty(field, out var rows) ? rows.EnumerateArray() : default)
        {
            var type = definition.GetProperty("type").GetString()!;
            yield return new(definition.GetProperty("id").GetString()!, type, packId,
                type == LegacyGeneratedRecipe.GenericStructureType ? LegacyGeneratedRecipe.FromRow(definition) : null);
        }
    }

    public bool TryGet(string id, out LegacyCatalogEntry entry) => entries.TryGetValue(id, out entry!);
}

public enum LegacyResolutionTier
{
    /// <summary>The catalog registers the ID, or the ID that replaced it.</summary>
    Exact,
    /// <summary>A GenericStructure child resolved through its installed parent's recipe, directly or by alias.</summary>
    Generated,
    /// <summary>An unresolved departure bell, replaced by the bundled default bell (D1).</summary>
    DefaultBell,
    /// <summary>Not provided; P10-06 omits the holder by its family's cascade.</summary>
    Omitted,
}

/// <summary>How one ID resolved. <see cref="TargetId"/> is the installed contribution: the ID itself
/// or its replacement (exact), the GenericStructure parent (generated, with <see cref="Color"/> and <see cref="Sprite"/>),
/// the child (aliased), or the default bell. <see cref="TargetType"/> is its prepared type, for P10-06's revalidation.</summary>
public sealed record LegacyResolvedId(string Id, LegacyResolutionTier Tier, string? TargetId, string? TargetType, string? PackId,
    int? Color = null, int? Sprite = null)
{
    public bool Kept => Tier != LegacyResolutionTier.Omitted;
}

/// <summary>The outcome of one contribution reference of <see cref="LegacyWorldModel.Contributions"/>.</summary>
public sealed record LegacyReferenceOutcome(LegacyContributionReference Reference, LegacyResolvedId Resolution);

/// <summary>The outcome of a station listener's population ID (RESOLVE-F06): the structure contribution
/// its population resolves through. It follows its structure (IMPORT-F08); there is no bell tier.</summary>
public sealed record LegacyPopulationOutcome(int ListenerId, int? HolderId, LegacyResolvedId Resolution);

/// <summary>One distinct ID with its identity and how its references resolved, for the report (P10-07).</summary>
public sealed record LegacyIdSummary(string Id, IReadOnlyList<LegacyIdentityMatch> Identity, IReadOnlyList<string> Families,
    int References, int Kept, int Substituted, int Omitted, int Populations);

public sealed class LegacyResolution
{
    /// <summary>One outcome per contribution reference, in <see cref="LegacyWorldModel.Contributions"/> order.</summary>
    public required IReadOnlyList<LegacyReferenceOutcome> Outcomes { get; init; }
    /// <summary>One outcome per listener with a population ID, in listener order.</summary>
    public required IReadOnlyList<LegacyPopulationOutcome> Populations { get; init; }
    /// <summary>Every distinct ID, in ordinal order.</summary>
    public required IReadOnlyList<LegacyIdSummary> Ids { get; init; }

    public int Count(LegacyResolutionTier tier) => Outcomes.Count(o => o.Resolution.Tier == tier);
}

public static class LegacyContributionResolver
{
    /// <summary>The bundled default departure bell (プルルル), the one D1 stand-in.</summary>
    public const string DefaultBellId = "{9B087AEA-6E9C-48cd-A1F3-1B774500752E}";
    public const string BellFamily = "departure-bells";

    public static LegacyResolution Resolve(LegacyWorldModel model, LegacyContributionCatalog catalog, LegacyIdentityIndex? index = null)
    {
        index ??= LegacyIdentityIndex.Shipped;
        var outcomes = model.Contributions.Select(r => new LegacyReferenceOutcome(r, Resolve(r.Id, r.Family == BellFamily, catalog))).ToArray();
        var populations = model.Listeners.Where(l => l.Population is not null)
            .Select(l => new LegacyPopulationOutcome(l.SourceId, l.HolderId, Resolve(l.Population!, bell: false, catalog))).ToArray();
        var byId = outcomes.ToLookup(o => o.Reference.Id, StringComparer.Ordinal);
        var populationsById = populations.ToLookup(p => p.Resolution.Id, StringComparer.Ordinal);
        var ids = byId.Select(g => g.Key).Concat(populationsById.Select(g => g.Key)).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(id =>
            {
                var refs = byId[id].ToArray();
                return new LegacyIdSummary(id, index.Find(id), refs.Select(o => o.Reference.Family).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                    refs.Length,
                    refs.Count(o => o.Resolution.Tier is LegacyResolutionTier.Exact or LegacyResolutionTier.Generated),
                    refs.Count(o => o.Resolution.Tier == LegacyResolutionTier.DefaultBell),
                    refs.Count(o => o.Resolution.Tier == LegacyResolutionTier.Omitted),
                    populationsById[id].Count());
            }).ToArray();
        return new() { Outcomes = outcomes, Populations = populations, Ids = ids };
    }

    /// <summary>Resolves one ID in the tiers above. <paramref name="bell"/>: the reference is a departure bell.</summary>
    public static LegacyResolvedId Resolve(string id, bool bell, LegacyContributionCatalog catalog)
    {
        // A ported structure can retain its original ID as a selector. A saved
        // structure needs its placeable child when it refers to that selector.
        var childId = StructureContributionAliases.GeneratedChild(id);
        if (catalog.TryGet(id, out var exact) &&
            (childId == null || exact.Type != LegacyGeneratedRecipe.GenericStructureType))
            return new(id, LegacyResolutionTier.Exact, id, exact.Type, exact.PackId);
        if (ResolveGenerated(id, catalog) is { } generated)
            return generated;
        if (childId != null && ResolveGenerated(childId, catalog) is { } alias)
            return alias with { Id = id, TargetId = childId };
        if (StructureContributionAliases.Replacement(id) is { } replacementId && catalog.TryGet(replacementId, out var replacement))
            return new(id, LegacyResolutionTier.Exact, replacementId, replacement.Type, replacement.PackId);
        if (bell && catalog.TryGet(DefaultBellId, out var defaultBell))
            return new(id, LegacyResolutionTier.DefaultBell, DefaultBellId, defaultBell.Type, defaultBell.PackId);
        return new(id, LegacyResolutionTier.Omitted, null, null, null);
    }

    private static LegacyResolvedId? ResolveGenerated(string id, LegacyContributionCatalog catalog)
    {
        if (LegacyGeneratedId.TryParse(id, out var parent, out var color, out var sprite) &&
            catalog.TryGet(parent, out var generator) && generator.Recipe is { } recipe &&
            color < recipe.Colors && sprite < recipe.Sprites)
            return new(id, LegacyResolutionTier.Generated, parent, generator.Type, generator.PackId, color, sprite);
        return null;
    }
}
