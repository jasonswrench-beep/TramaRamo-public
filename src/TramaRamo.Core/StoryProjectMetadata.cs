using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryProjectMetadata(string Title, string Author, string MetadataPartName);

public sealed partial class StoryProject
{
    private const int MaxProjectMetadataBytes = 256 * 1024;
    private sealed record ProjectMetadataTarget(PartDocument StoryPart, LexicalXml StoryXml, XElement AuthorProperty,
        PartDocument MetadataPart, LexicalXml MetadataXml, XElement Title, XElement Creator);

    private ProjectMetadataTarget ResolveProjectMetadataTarget()
    {
        PartDocument BoundedControlPart(string partName, long maxBytes)
        {
            if (!_entrySizes.TryGetValue(partName, out var size)) throw new InvalidDataException("Missing metadata control part: " + partName);
            if (size > maxBytes) throw new NotSupportedException("This package control part exceeds the supported metadata editing limit: " + partName);
            return GetPart(partName);
        }
        const string relationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";
        XNamespace relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
        var rels = StructuralXmlFor(BoundedControlPart("_rels/.rels", 256 * 1024)).Document.Root!;
        if (rels.Name != relationships + "Relationships") throw new NotSupportedException("Package metadata relationships are not mapped.");
        var links = rels.Elements().Where(element => (string?)element.Attribute("Type") == relationshipType).ToArray();
        if (links.Length != 1 || links[0].Name != relationships + "Relationship"
            || links[0].Attributes().Any(attribute => attribute.IsNamespaceDeclaration || attribute.Name.Namespace != XNamespace.None
                || attribute.Name.LocalName is not ("Type" or "Target" or "Id"))
            || string.IsNullOrWhiteSpace((string?)links[0].Attribute("Id")))
            throw new NotSupportedException("Choose one exact internal core-properties relationship.");
        var relationshipId = links[0].Attribute("Id")!.Value;
        if (rels.Elements().Count(element => (string?)element.Attribute("Id") == relationshipId) != 1
            || links[0].Nodes().Any(node => node is not XText text || !string.IsNullOrWhiteSpace(text.Value)))
            throw new NotSupportedException("The metadata relationship identity or content is ambiguous.");
        var rawTarget = (string?)links[0].Attribute("Target") ?? "";
        var name = rawTarget.StartsWith('/') ? rawTarget[1..] : rawTarget;
        if (!name.StartsWith("package/services/metadata/core-properties/", StringComparison.Ordinal)
            || !name.EndsWith(".psmdcp", StringComparison.Ordinal) || name.Length > 240
            || name.Contains('\\') || name.Contains(':') || name.Contains('%') || name.Contains('?') || name.Contains('#')
            || name.Any(char.IsControl) || name.Split('/').Any(segment => segment is "" or "." or "..")
            || !_entrySizes.ContainsKey(name) || _entrySizes.Keys.Count(key=>key.Equals(name,StringComparison.OrdinalIgnoreCase)) != 1)
            throw new NotSupportedException("The metadata target is not one owned canonical package part.");
        if (_entrySizes[name] > MaxProjectMetadataBytes)
            throw new NotSupportedException("Metadata editing is limited to a 256 KiB existing core-properties part.");
        bool RefersToMetadata(string? target)
        {
            if (target == null || !Uri.TryCreate(new Uri("https://storycanvas-package.invalid/"), target, out var resolved)
                || resolved.Scheme != "https" || resolved.Host != "storycanvas-package.invalid") return false;
            return Uri.UnescapeDataString(resolved.AbsolutePath).Equals("/" + name, StringComparison.OrdinalIgnoreCase);
        }
        if (rels.Elements().Count(element => (string?)element.Attribute("TargetMode") != "External"
            && RefersToMetadata((string?)element.Attribute("Target"))) != 1)
            throw new NotSupportedException("Another package relationship also owns the metadata target.");

        XNamespace contentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
        const string metadataType = "application/vnd.openxmlformats-package.core-properties+xml";
        var types = StructuralXmlFor(BoundedControlPart("[Content_Types].xml", 4 * 1024 * 1024)).Document.Root!;
        var overrides = types.Elements().Where(element => RefersToMetadata((string?)element.Attribute("PartName"))).ToArray();
        var defaults = types.Elements().Where(element =>
            string.Equals((string?)element.Attribute("Extension"), "psmdcp", StringComparison.OrdinalIgnoreCase)).ToArray();
        var declaration = overrides.Length == 1 ? overrides[0] : defaults.Length == 1 && overrides.Length == 0 ? defaults[0] : null;
        if (types.Name != contentTypes + "Types" || declaration == null
            || declaration.Name != contentTypes + (overrides.Length == 1 ? "Override" : "Default")
            || (string?)declaration.Attribute("ContentType") != metadataType
            || (overrides.Length == 1 ? (string?)declaration.Attribute("PartName") != "/" + name
                : (string?)declaration.Attribute("Extension") != "psmdcp")
            || declaration.Attributes().Any(attribute => attribute.Name != XName.Get("ContentType")
                && attribute.Name != XName.Get(overrides.Length == 1 ? "PartName" : "Extension"))
            || declaration.Nodes().Any(node => node is not XText text || !string.IsNullOrWhiteSpace(text.Value)))
            throw new NotSupportedException("The metadata content type is missing, ambiguous or unmapped.");

        var metadataPart = GetPart(name); var metadata = StructuralXmlFor(metadataPart);
        XNamespace core = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
        XNamespace dc = "http://purl.org/dc/elements/1.1/";
        var metadataRoot = metadata.Document.Root ?? throw new NotSupportedException("The metadata root is missing.");
        if (metadataRoot.Name != core + "coreProperties") throw new NotSupportedException("The metadata root is not mapped.");
        XElement Field(string local)
        {
            var matches = metadataRoot.Elements().Where(element=>element.Name.LocalName == local).ToArray();
            if (matches.Length != 1 || matches[0].Name != dc + local || matches[0].HasAttributes
                || matches[0].Nodes().Any(node=>node.GetType()!=typeof(XText)))
                throw new NotSupportedException("The metadata " + local + " field is missing, rich or ambiguous.");
            return matches[0];
        }
        var title = Field("title"); var creator = Field("creator");
        var storyPart = GetPart("story/story.xml"); var story = StructuralXmlFor(storyPart);
        var root = story.Document.Root!;
        var lists = root.Elements().Where(element=>element.Name.LocalName=="propLst").ToArray();
        if (root.Name.LocalName!="story" || lists.Length!=1 || lists[0].Name.Namespace!=root.Name.Namespace)
            throw new NotSupportedException("The direct project-property list is ambiguous.");
        var authors = lists[0].Elements().Where(element=>(string?)element.Attribute("id")=="18").ToArray();
        if (authors.Length!=1 || authors[0].Name!=root.Name.Namespace+"prop"
            || authors[0].Attributes().Any(attribute=>attribute.Name!=XName.Get("id"))
            || authors[0].Nodes().Any(node=>node.GetType()!=typeof(XText)) || authors[0].Value!=creator.Value)
            throw new NotSupportedException("The project and metadata author values are missing, ambiguous or different.");
        return new(storyPart,story,authors[0],metadataPart,metadata,title,creator);
    }

    public StoryProjectMetadata GetProjectMetadata()
    {
        var target=ResolveProjectMetadataTarget();
        return new(target.Title.Value,target.Creator.Value,target.MetadataPart.Name);
    }

    public bool CanEditProjectMetadata()
    {
        RefreshStructuralCache();
        const string capability = "project-metadata";
        if (_structuralCapabilities.TryGetValue(capability, out var supported)) return supported;
        try { _=ResolveProjectMetadataTarget(); return _structuralCapabilities[capability] = true; }
        catch(Exception error) when(error is ArgumentException or InvalidOperationException or NotSupportedException
            or InvalidDataException or IOException or XmlException) { return _structuralCapabilities[capability] = false; }
    }

    /// <summary>Edits only the owned stored title and paired author fields as one exact package-history action.</summary>
    public void UpdateProjectMetadata(string title,string author)
    {
        ArgumentNullException.ThrowIfNull(title); ArgumentNullException.ThrowIfNull(author);
        if (title.Length > 1024 || author.Length > 1024)
            throw new ArgumentException("Raw metadata input is limited to 1,024 characters per field before trimming.");
        new StoryNewProjectOptions { Title=title, Author=author }.Validate();
        title=title.Trim(); author=author.Trim();
        var target=ResolveProjectMetadataTarget();
        TextPatch Content(LexicalXml xml,XElement element,string value) => element.IsEmpty
            ? xml.AppendChild(element,LexicalXml.EscapeText(value)) : xml.Content(element,value);
        var patches=new List<TextPatch>();
        if(target.Title.Value!=title) patches.Add(Content(target.MetadataXml,target.Title,title));
        if(target.Creator.Value!=author) patches.Add(Content(target.MetadataXml,target.Creator,author));
        if(patches.Count==0) return;
        var metadataBytes = target.MetadataPart.Encode(LexicalXml.Apply(target.MetadataXml.Text,patches));
        if (metadataBytes.Length > MaxProjectMetadataBytes)
            throw new NotSupportedException("The edited core-properties part would exceed the 256 KiB metadata editing limit.");
        var replacements=new Dictionary<string,byte[]> { [target.MetadataPart.Name]=metadataBytes };
        if(target.AuthorProperty.Value!=author)
            replacements.Add(target.StoryPart.Name,target.StoryPart.Encode(LexicalXml.Apply(target.StoryXml.Text,
                [Content(target.StoryXml,target.AuthorProperty,author)])));
        ApplyPackageChanges(replacements,new Dictionary<string,byte[]>(),[]);
    }
}
