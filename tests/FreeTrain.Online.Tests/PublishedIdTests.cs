using FreeTrain.Online.Content;
using Xunit;

namespace FreeTrain.Online.Tests;

/// <summary>Saves name bundled contributions by ID: none may disappear or change by accident.</summary>
public class PublishedIdTests
{
    [Fact]
    public void Bundled_contribution_ids_match_the_published_list()
    {
        const string list = "tests/fixtures/published-ids.txt";
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "FreeTrain.Online.slnx"))) root = root.Parent;
        var published = File.ReadLines(Path.Combine(root!.FullName, list))
            .Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').ToArray();
        var current = PreparedContentCatalog.Bundled.Definitions.Select(d => d.Id).ToArray();

        var problems = published.Except(current, StringComparer.Ordinal).Select(id => $"missing from the plugins (breaks saves that use it): {id}")
            .Concat(current.Except(published, StringComparer.Ordinal).Select(id => $"new, add it to {list}: {id}"))
            .Concat(published.GroupBy(id => id, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => $"listed twice in {list}: {g.Key}"))
            .ToArray();
        Assert.True(problems.Length == 0, string.Join("\n", problems));
    }
}
