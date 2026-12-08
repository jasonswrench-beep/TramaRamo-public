using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>An immutable selected-object snapshot belonging to one open project session.</summary>
public sealed class StoryObjectClipboard
{
    internal Guid ProjectIdentity { get; }
    internal string SourcePart { get; }
    internal LexicalXml Source { get; }
    internal XElement[] Nodes { get; }
    internal bool HasPartResources { get; }
    internal IReadOnlyList<StoryClipboardImage> Images { get; }
    public StoryImageResourceBundle? ImageResources { get; }
    public int ObjectCount => Nodes.Length;
    public string PlainText { get; }
    public bool IsCut { get; }
    /// <summary>The source project's <see cref="StoryProject.FontScale"/>; null for clipboards written before it was recorded.</summary>
    public double? SourceFontScale { get; internal set; }
    internal StoryObjectClipboard(Guid identity, string part, string xml, string plainText, bool isCut, IReadOnlyList<StoryClipboardImage>? images=null, StoryImageResourceBundle? imageResources=null)
    {
        ProjectIdentity=identity; SourcePart=part; Source=new LexicalXml(xml); PlainText=plainText; IsCut=isCut; Images=images?.ToArray() ?? []; ImageResources=imageResources;
        if(Images.Count>5000 || Images.Any(i=>i==null || i.AssetId==null || i.PartName==null || i.MediaHash==null || i.DeclarationHash==null || i.RelationshipType==null
            || !Guid.TryParseExact(i.AssetId,"D",out var imageId) || imageId==Guid.Empty || !i.PartName.StartsWith("story/media/",StringComparison.Ordinal)
            || i.MediaHash.Length!=64 || i.DeclarationHash.Length!=64 || i.MediaHash.Any(c=>!Uri.IsHexDigit(c)) || i.DeclarationHash.Any(c=>!Uri.IsHexDigit(c))
            || i.RelationshipType is not ("media" or "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image")))
            throw new InvalidDataException("The clipboard contains invalid image bindings.");
        if (imageResources != null && (Images.Count != imageResources.ImageCount || imageResources.Records.Any(r =>
            !Images.Any(i => i.AssetId.Equals(r.AssetId, StringComparison.OrdinalIgnoreCase) && i.PartName == r.SourcePart && i.MediaHash.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)))))
            throw new InvalidDataException("Portable image resources do not match the selected clipboard bindings.");
        foreach(var image in Images)PreservingZip.ValidateAddedName(image.PartName);
        if (Source.Document.Root?.Name != XName.Get("objects")) throw new InvalidDataException("The clipboard object document is invalid.");
        if (Source.Elements.Length>100000) throw new NotSupportedException("The clipboard contains too many XML records.");
        Nodes=Source.Document.Root.Elements().ToArray();
        if (Nodes.Length is <1 or >1000) throw new NotSupportedException("Copy between one and 1,000 supported objects.");
        HasPartResources=Nodes.Any(n=>n.Name.LocalName is "pic" or "picture" or "image") || Nodes.SelectMany(n=>n.DescendantsAndSelf()).Attributes()
            .Any(a=>a.Value.Length>0 && (a.Name.LocalName is "assetG" or "thumbG" or "origThumbG" or "embed" or "relId" || a.Name.NamespaceName.Contains("relationships",StringComparison.Ordinal)));
    }
    public string ToJson() => JsonSerializer.Serialize(new { format="StoryCanvas.Objects", version=1, project=ProjectIdentity, part=SourcePart,
        xml=Source.Text, text=PlainText, cut=IsCut, images=Images, portableResources=ImageResources?.ToJson(), fontScale=SourceFontScale }, new JsonSerializerOptions { DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
}

public sealed partial class StoryProject
{
    private const int MaxObjectClipboardBytes=8*1024*1024;

    public StoryObjectClipboard CopyObjects(IEnumerable<StoryObject> selection, bool forCut=false)
    {
        var source=ResolveStructuralObjects(selection);
        var nodes=source.Nodes.OrderBy(n=>Number(n,"zOrder",0)).ThenBy(source.Xml.Index).ToArray();
        var xml="<objects>"+string.Concat(nodes.Select(n=>SealObjectNamespaces(source.Xml,n)))+"</objects>";
        if (Encoding.UTF8.GetByteCount(xml)>MaxObjectClipboardBytes) throw new NotSupportedException("The selected objects exceed the 8 MiB clipboard limit.");
        var result=new StoryObjectClipboard(_identity,source.Part.Name,xml,string.Join(Environment.NewLine,nodes.Select(n=>source.Models.Single(o=>o.Id==A(n,"g")).Text)),forCut,CaptureClipboardImages(nodes,source.Part.Name));
        result.SourceFontScale = FontScale;
        ValidateClipboardNodes(result);
        // Optional bounded transport extension. Unsupported/large resources retain
        // the tested source-session snapshot; they never make ordinary Copy fail.
        var withoutResources = result;
        if (result.Images.Count > 0)
        {
            try
            {
                var resources = CaptureClipboardImageResources(result);
                result = new StoryObjectClipboard(_identity, source.Part.Name, xml, result.PlainText, forCut, result.Images, resources) { SourceFontScale = FontScale };
                if (Encoding.UTF8.GetByteCount(result.ToJson()) > MaxObjectClipboardBytes) result = withoutResources;
            }
            catch (Exception error) when (error is NotSupportedException or InvalidDataException) { result = withoutResources; }
        }
        if (Encoding.UTF8.GetByteCount(result.ToJson())>MaxObjectClipboardBytes) throw new NotSupportedException("The selected objects exceed the 8 MiB serialized clipboard limit.");
        return result;
    }

    /// <summary>Reads only the versioned StoryCanvas format. It never fetches external resources.</summary>
    public StoryObjectClipboard ReadObjectClipboard(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length>MaxObjectClipboardBytes || Encoding.UTF8.GetByteCount(json)>MaxObjectClipboardBytes)
            throw new NotSupportedException("The clipboard payload exceeds the 8 MiB limit.");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=8});var root=doc.RootElement;
        if(root.GetProperty("format").GetString()!="StoryCanvas.Objects" || root.GetProperty("version").GetInt32()!=1)
            throw new NotSupportedException("This object clipboard format is not supported.");
        var identity=root.GetProperty("project").GetGuid();var part=root.GetProperty("part").GetString() ?? "";
        if(identity==Guid.Empty || part.Length==0)throw new InvalidDataException("The clipboard has no source ownership.");
        PreservingZip.ValidateAddedName(part);
        var data=new StoryObjectClipboard(identity,part,root.GetProperty("xml").GetString() ?? "",root.GetProperty("text").GetString() ?? "",root.GetProperty("cut").GetBoolean(),root.TryGetProperty("images",out var imageData)?JsonSerializer.Deserialize<StoryClipboardImage[]>(imageData.GetRawText()) : null,
            root.TryGetProperty("portableResources", out var resources) && resources.ValueKind != JsonValueKind.Null ? StoryImageResourceBundle.FromJson(resources.GetString()!) : null);
        if (root.TryGetProperty("fontScale", out var scale) && scale.ValueKind != JsonValueKind.Null)
        {
            var value = scale.GetDouble();
            if (!double.IsFinite(value) || value is < 0.05 or > 20) throw new InvalidDataException("The clipboard font scale is outside its bounds.");
            data.SourceFontScale = value;
        }
        ValidateClipboardNodes(data);return data;
    }

    private static void ValidateClipboardNodes(StoryObjectClipboard data)
    {
        foreach(var node in data.Nodes) ValidateStructuralNode(node);
        if(data.Nodes.Select(n=>A(n,"g")).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=data.Nodes.Length)
            throw new InvalidDataException("The clipboard has ambiguous object identities.");
        var owned=data.Nodes.SelectMany(n=>n.DescendantsAndSelf()).Attributes().Where(a=>!a.IsNamespaceDeclaration && a.Name.Namespace==XNamespace.None
            && a.Name.LocalName is "g" or "verG" && Guid.TryParse(a.Value,out var id) && id!=Guid.Empty).Select(a=>a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(data.Nodes.SelectMany(n=>n.DescendantNodes().OfType<XText>()).Any(t=>owned.Any(id=>ContainsSourceReference(t.Value,id))))
            throw new NotSupportedException("Embedded object references are not mapped for clipboard transfer yet.");
        if(data.Nodes.SelectMany(n=>n.DescendantsAndSelf()).Attributes().Any(a=>a.Name.LocalName is "assetG" or "layoutG" or "masterG" or "styleG" or "fontG" && owned.Contains(a.Value)))
            throw new NotSupportedException("The clipboard has ambiguous object and resource ownership.");
    }

    private (PartDocument Part,LexicalXml Xml,XElement Container) ClipboardTarget(StoryObjectClipboard data,StorySlide slide,string layerId)
    {
        ArgumentNullException.ThrowIfNull(data);ArgumentNullException.ThrowIfNull(slide);ArgumentNullException.ThrowIfNull(layerId);
        if(data.ProjectIdentity!=_identity)
        {
            return PortableClipboardTarget(data,slide,layerId);
        }
        if(slide.ProjectIdentity!=_identity)throw new InvalidOperationException("The target slide does not belong to the open project.");
        slide=Slides.SingleOrDefault(s=>s.PartName==slide.PartName && s.Id==slide.Id) ?? throw new InvalidOperationException("The target slide is no longer available.");
        if(slide.PartName!=data.SourcePart && ClipboardNeedsImageTransfer(data)) ValidateClipboardImages(data, false);
        return ObjectInsertionTarget(slide,layerId);
    }

    private (PartDocument Part,LexicalXml Xml,XElement Container) ObjectInsertionTarget(StorySlide slide,string layerId)
    {
        ArgumentNullException.ThrowIfNull(slide);ArgumentNullException.ThrowIfNull(layerId);
        if(slide.ProjectIdentity!=_identity)throw new InvalidOperationException("The target slide does not belong to the open project.");
        slide=Slides.SingleOrDefault(s=>s.PartName==slide.PartName && s.Id==slide.Id) ?? throw new InvalidOperationException("The target slide is no longer available.");
        var part=GetPart(slide.PartName);var xml=StructuralXmlFor(part);var owner=xml.Document.Root!;
        if(layerId.Length>0)owner=Child(owner,"sldLayerLst")?.Elements().SingleOrDefault(e=>A(e,"g")==layerId)
            ?? throw new InvalidOperationException("The target layer is no longer available.");
        var container=Child(owner,"shapeLst") ?? throw new NotSupportedException("The target has no mapped object list.");
        var roots=container.Elements().Where(n=>A(n,"parentG").Length==0).ToArray();
        if(roots.Any(n=>A(n,"g").Length==0 || !double.IsFinite(Number(n,"zOrder",double.NaN)))
            || roots.Select(n=>A(n,"g")).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=roots.Length)
            throw new NotSupportedException("The target has unmapped object order/ownership.");
        var siblings=container.Elements().Where(n=>A(n,"g").Length>0).GroupBy(n=>A(n,"g"),StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.OrdinalIgnoreCase);
        foreach(var parent in container.Elements())
            foreach(var reference in Child(parent,"childLst")?.Elements().Where(e=>e.Name.LocalName=="g") ?? [])
                if(!siblings.TryGetValue(reference.Value.Trim(),out var children) || children.Length!=1 || !A(children[0],"parentG").Equals(A(parent,"g"),StringComparison.OrdinalIgnoreCase))
                    throw new NotSupportedException("The target contains unresolved group/object ownership.");
        return(part,xml,container);
    }

    public bool CanPasteObjects(StoryObjectClipboard? data,StorySlide? slide,string layerId="")
    {
        if(data==null || slide==null)return false;
        try{_=ClipboardTarget(data,slide,layerId);return true;}
        catch(Exception e)when(e is ArgumentException or InvalidOperationException or NotSupportedException or System.Xml.XmlException or IOException or InvalidDataException){return false;}
    }

    public IReadOnlyList<StoryObject> PasteObjects(StoryObjectClipboard data,StorySlide slide,string layerId="",double dx=20,double dy=20)
    {
        if(!double.IsFinite(dx) || !double.IsFinite(dy))throw new ArgumentException("Paste offsets must be finite.");
        var target=ClipboardTarget(data,slide,layerId);ValidateClipboardNodes(data);
        if(data.ProjectIdentity!=_identity)return PastePortableObjects(data,slide,layerId,dx,dy);
        if(data.Images.Count>0)ValidateClipboardImageVersions(data);
        IReadOnlyList<StoryObject>? added=null;
        RunTransaction(()=>
        {
            if(target.Part.Name!=data.SourcePart && ClipboardNeedsImageTransfer(data))
            {
                ValidateClipboardImages(data, true);
                ApplyClipboardImageRelationships(data,target.Part.Name);
            }
            added=InsertObjectCopies(data.Source,data.Nodes,target.Part,target.Xml,target.Container,layerId,dx,dy,!data.IsCut);
        });
        return added!;
    }

    private static string SealObjectNamespaces(LexicalXml xml,XElement node)
    {
        var scope=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var owner in node.AncestorsAndSelf())
            foreach(var attr in owner.Attributes().Where(a=>a.IsNamespaceDeclaration))
                scope.TryAdd(attr.Name.LocalName=="xmlns"?"":attr.Name.LocalName,attr.Value);
        scope.TryAdd("",node.GetDefaultNamespace().NamespaceName);
        var own=node.Attributes().Where(a=>a.IsNamespaceDeclaration).Select(a=>a.Name.LocalName=="xmlns"?"":a.Name.LocalName).ToHashSet(StringComparer.Ordinal);
        var declarations=string.Concat(scope.Where(p=>p.Key!="xml" && !own.Contains(p.Key)).OrderBy(p=>p.Key,StringComparer.Ordinal)
            .Select(p=>" xmlns"+(p.Key.Length==0?"":":"+p.Key)+"=\""+LexicalXml.EscapeAttribute(p.Value)+"\""));
        var span=xml.Spans[xml.Index(node)];var raw=xml.RawElement(node);
        return declarations.Length==0?raw:raw.Insert(span.StartEnd-span.Start-(span.IsEmpty?2:1),declarations);
    }
}
