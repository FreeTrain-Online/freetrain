using System.Globalization;
using FreeTrain.Online.Simulation;

namespace FreeTrain.Online.Content;

// Exact terrain state/save/transport dispatch; distinct from the reference-world profile.
// The bundled pack owns the system ground; every composed pack contributes its forests,
// terraces and creeks (W1: a world requires the server's whole enabled set).
public static class TerrainProfiles
{
    private static readonly Lazy<TerrainProfile> bundled = new(() => Compose(PreparedContentCatalog.Bundled, []));
    public static TerrainProfile Bundled => bundled.Value;
    /// <summary>The terrain of the server's active composed profile (<see cref="ContentProfiles.Active"/>).</summary>
    public static TerrainProfile Active => ContentProfiles.Active.Terrain;
    /// <summary>The active profile, for a world requiring it or a subset of its packs (W1: widened on load).</summary>
    public static TerrainProfile? Resolve(string ruleset, string contentVersion, IEnumerable<TerrainPack> packs) =>
        Active.Covers(ruleset, contentVersion, packs) ? Active : null;

    /// <summary>
    /// <paramref name="system"/>'s ground and terrain handlers, then each optional pack's, in order.
    /// An optional definition whose recipe cannot run is left out and reported in <paramref name="skipped"/>.
    /// </summary>
    internal static TerrainProfile Compose(PreparedContentCatalog system, IReadOnlyList<PreparedContentCatalog> optional,
        List<ContentDiagnostic>? skipped = null)
    {
        // Flat ground and MountainVoxel are color geometry, not bitmap contributions. These
        // explicit runtime identities must never be sent to the prepared recipe lookup.
        var ground = new[] { "spring", "winter", "water", "underground" }.Select(kind =>
            new DefinitionReference(system.PackId, $"system:ground/{kind}", $"system:ground/{kind}")).ToArray();
        var definitions = new List<TerrainDefinition> { new(new(system.PackId, TerrainProfile.MountainId,
            TerrainProfile.MountainGeometry), TerrainOccupantKind.Mountain) };
        foreach (var catalog in new[] { system }.Concat(optional))
            foreach (var recipe in catalog.RenderRecipes.Where(r => r.Handler is "forest" or "terrace" or "creek"))
            {
                try
                {
                    RequireReady(recipe, recipe.Handler);
                    var kind = recipe.Handler == "terrace" ? TerrainOccupantKind.Terrace :
                        recipe.Handler == "creek" ? TerrainOccupantKind.Creek : TerrainOccupantKind.Mountain;
                    var fields = recipe.Data.GetProperty("fields");
                    int Number(string name) => int.Parse(fields.GetProperty(name).GetString()!, CultureInfo.InvariantCulture);
                    var definition = new TerrainDefinition(new(catalog.PackId, recipe.Id, recipe.Id), kind,
                        recipe.Handler == "forest" ? Number("count") : 0,
                        recipe.Handler == "forest" ? Number("density") : 0,
                        recipe.Handler == "forest" ? Number("price") : 0)
                    {
                        TreePicture = recipe.Handler == "forest" ? Picture(recipe, "tree/0") : null,
                        GroundPicture = recipe.Handler == "forest" ? Picture(recipe, "ground") : null,
                    };
                    if (definition.TreeSpriteCount < 0 || definition.TreeDensity is < 0 or > ForestTerrain.MaxDensity || definition.Price < 0)
                        throw new ArgumentException("Invalid terrain handler values.");
                    definitions.Add(definition);
                }
                catch (Exception e) when (catalog != system && skipped != null && ContentDiagnostic.Recoverable(e))
                {
                    skipped.Add(new(catalog.PackId, recipe.Id, "terrain", e.Message));
                }
            }
        return new(new[] { system }.Concat(optional).Select(c => new TerrainPack(c.PackId, c.Version)), ground, definitions);
    }
    private static string? Picture(RenderRecipe recipe, string frame) => recipe.Data.GetProperty("frames").EnumerateArray()
        .Where(f => f.GetProperty("key").GetString() == frame)
        .Select(f => f.TryGetProperty("pictureId", out var id) ? id.GetString() : null).FirstOrDefault();
    private static void RequireReady(RenderRecipe? recipe, string handler)
    {
        if (recipe is null || recipe.Handler != handler || recipe.Data.GetProperty("status").GetString() != "ready" ||
            !recipe.Data.GetProperty("frames").EnumerateArray().Any(f => f.GetProperty("status").GetString() == "ready") ||
            recipe.Data.GetProperty("frames").EnumerateArray().Any(f => f.GetProperty("status").GetString() is not ("ready" or "invisible")))
            throw new ArgumentException("Unavailable prepared terrain recipe.");
    }
}
