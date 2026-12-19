using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace FreeTrain.Online.Content.Loader;

public sealed record CategoryIcon(string Src, int Index);
public sealed record CategoryNode(string Id, string? ParentId, string NameEn, string NameJa, CategoryIcon? Icon);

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
                var enEl = child.Elements("name").FirstOrDefault(e => e.Attribute("lang") is null);
                var jaEl = child.Elements("name").FirstOrDefault(e => e.Attribute("lang")?.Value == "ja");
                var en = (enEl?.Value ?? "").Trim();
                var ja = (jaEl?.Value ?? "").Trim();
                if (string.IsNullOrEmpty(ja)) ja = en;
                CategoryIcon? icon = null;
                var iconEl = child.Element("icon");
                if (iconEl != null)
                {
                    var src = Path.GetFileNameWithoutExtension((iconEl.Attribute("src")?.Value ?? "").Trim());
                    var idx = int.Parse((iconEl.Attribute("index")?.Value ?? "0").Trim(), CultureInfo.InvariantCulture);
                    icon = new CategoryIcon(src, idx);
                }
                nodes.Add(new CategoryNode(id, parentId, en, ja, icon));
                Walk(child, id);
            }
        }
        Walk(root, null);
        return new CategoryTree(nodes);
    }
}
