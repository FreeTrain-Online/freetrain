using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

/// <summary>An optional-pack definition left out of the composed profile because it cannot run.</summary>
public sealed record ContentDiagnostic(string PackId, string ContributionId, string Part, string Reason)
{
    internal static bool Recoverable(Exception e) =>
        e is ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or InvalidDataException;
}

/// <summary>
/// One gameplay profile composed from every enabled pack (multi-pack design §2). The bundled pack owns
/// the port's system definitions; each optional pack adds what its prepared rules bind, in pack ID order.
/// W1: every world on a server requires the server's whole enabled set, and a save that requires a
/// subset of it loads and is widened. ExAV binds saves by contribution ID only, so an installed plugin a
/// world never uses has no effect on it.
/// </summary>
public static class ContentProfiles
{
    private static volatile RailwayProfile? active;

    /// <summary>The profile new and loaded worlds use: the bundled profile unless <see cref="Activate"/> chose a composition.</summary>
    public static RailwayProfile Active => active ?? RailwayProfiles.Bundled;

    /// <summary>Makes <paramref name="profile"/> the server's profile. Running sessions keep the profile they opened with.</summary>
    public static void Activate(RailwayProfile profile) => Activate(profile, []);

    /// <summary>Makes <paramref name="profile"/> active with the optional rules it was composed from.</summary>
    public static void Activate(RailwayProfile profile, IReadOnlyList<PreparedContentCatalog> rules)
    {
        activeRules = rules;
        active = profile == RailwayProfiles.Bundled ? null : profile;
    }
    private static volatile IReadOnlyList<PreparedContentCatalog> activeRules = [];
    /// <summary>The optional packs' gameplay records behind <see cref="Active"/>.</summary>
    public static IReadOnlyList<PreparedContentCatalog> ActiveRules => activeRules;

    /// <summary>Whether an enabled pack has this contribution or recipe ID: the lookup for a save written with other pack versions.</summary>
    public static bool Knows(string pack, string id) => PreparedContentCatalog.Bundled.FindDefinition(pack, id) != null ||
        PreparedContentCatalog.Bundled.FindRenderRecipe(pack, id) != null || activeRules.Any(r => r.FindDefinition(pack, id) != null);

    /// <summary>Optional definitions left out of the most recent composition, for operator logs.</summary>
    public static IReadOnlyList<ContentDiagnostic> LastDiagnostics { get; private set; } = [];

    /// <summary>
    /// Composes <paramref name="bundled"/> with <paramref name="optional"/> rules catalogs. With no optional
    /// pack this is <see cref="RailwayProfiles.Bundled"/> itself, so a bundled-only server is unchanged.
    /// </summary>
    public static RailwayProfile Compose(PreparedContentCatalog bundled, IReadOnlyList<PreparedContentCatalog> optional,
        RollingStockCatalog? stock = null)
    {
        if (optional.Count == 0 && bundled == PreparedContentCatalog.Bundled) return RailwayProfiles.Bundled;
        var ordered = optional.OrderBy(c => c.PackId, StringComparer.Ordinal).ToArray();
        if (ordered.Any(c => !c.IsRules || c.PackId == bundled.PackId) || ordered.Select(c => c.PackId).Distinct(StringComparer.Ordinal).Count() != ordered.Length)
            throw new ArgumentException("Composed packs must be distinct optional rules catalogs.");
        var skipped = new List<ContentDiagnostic>();
        var terrain = TerrainProfiles.Compose(bundled, ordered, skipped);
        stock ??= RollingStockCatalog.Build(bundled, ordered);
        var profile = RailwayProfiles.Compose(bundled, ordered, terrain, stock, skipped);
        LastDiagnostics = skipped;
        return profile;
    }
}
