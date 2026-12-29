using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace FreeTrain.Online.Content.Loader;

public sealed record CategoryIcon(string Src, int Index);
/// <param name="Names">The name by language tag: <c>en</c> (the element without lang) and each &lt;name lang="…"&gt;.</param>
public sealed record CategoryNode(string Id, string? ParentId, IReadOnlyDictionary<string, string> Names, CategoryIcon? Icon);

public sealed class CategoryTree
{
    public ImmutableArray<CategoryNode> Nodes { get; }
    public FrozenSet<string> ValidIds { get; }

    public CategoryTree(IEnumerable<CategoryNode> nodes)
    {
        Nodes = nodes.ToImmutableArray();
        var ids = Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        ids.Add("00"); // "00" is always valid ("none" / uncategorized)
        ValidIds = ids.ToFrozenSet(StringComparer.Ordinal);
    }

    public static CategoryTree Load(string xmlPath)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = File.OpenRead(xmlPath);
        using var reader = XmlReader.Create(stream, settings);
        var doc = XDocument.Load(reader);
        var root = doc.Root ?? throw new InvalidDataException($"{xmlPath}: empty CategoryTree.xml.");
        var nodes = new List<CategoryNode>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Walk(XElement el, string? parentId)
        {
            foreach (var child in el.Elements("category"))
            {
                var id = (child.Attribute("id")?.Value ?? "").Trim();
                if (string.IsNullOrEmpty(id) || !seen.Add(id))
                    throw new InvalidDataException($"{xmlPath}: missing or duplicate category id '{id}'.");
                var names = new SortedDictionary<string, string>(StringComparer.Ordinal);
                foreach (var name in child.Elements("name"))
                {
                    var lang = name.Attribute("lang")?.Value ?? "en";
                    if (!PluginXmlParser.IsLocaleTag(lang) || name.Value.Trim() is not { Length: > 0 } text || !names.TryAdd(lang, text))
                        throw new InvalidDataException($"{xmlPath}: category '{id}' has an empty, duplicate or invalid name for '{lang}'.");
                }
                if (!names.ContainsKey("en")) throw new InvalidDataException($"{xmlPath}: category '{id}' has no English name.");
                CategoryIcon? icon = null;
                var iconEl = child.Element("icon");
                if (iconEl != null)
                {
                    var src = Path.GetFileNameWithoutExtension((iconEl.Attribute("src")?.Value ?? "").Trim());
                    var idx = int.Parse((iconEl.Attribute("index")?.Value ?? "0").Trim(), CultureInfo.InvariantCulture);
                    icon = new CategoryIcon(src, idx);
                }
                nodes.Add(new CategoryNode(id, parentId, names, icon));
                Walk(child, id);
            }
        }
        Walk(root, null);
        return new CategoryTree(nodes);
    }
}
