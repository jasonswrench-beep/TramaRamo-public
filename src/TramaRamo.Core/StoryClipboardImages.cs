using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace TramaRamo.Core;

internal sealed record StoryClipboardImage(string AssetId, string PartName, string MediaHash, string DeclarationHash, string RelationshipType);

public sealed partial class StoryProject
{
    private IReadOnlyList<StorySlide>? _imageClipboardModels;
    private readonly HashSet<StoryObjectClipboard> _validatedImageClipboards = [];
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static string RelationshipPart(string owner)
    {
        var slash=owner.LastIndexOf('/');return owner[..(slash+1)]+"_rels/"+owner[(slash+1)..]+".rels";
    }
    private static string HashImageBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static IEnumerable<string> ClipboardAssetIds(IEnumerable<XElement> nodes) => nodes.SelectMany(n=>n.DescendantsAndSelf()).Attributes()
        .Where(a=>!a.IsNamespaceDeclaration && a.Name.Namespace==XNamespace.None && a.Name.LocalName is "assetG" or "thumbG" or "origThumbG" && a.Value.Length>0 && !IsEmptySourceId(a.Value))
        .Select(a=>a.Value).Distinct(StringComparer.OrdinalIgnoreCase);

    private StoryClipboardImage? CurrentClipboardImage(string assetId,string sourcePart)
    {
        if(!_declaredAssets.Contains(assetId) || !_entrySizes.ContainsKey(sourcePart))return null;
        var declarations=_story.Current(_edits).Descendants().Where(e=>e.Name.LocalName=="media" && A(e,"g").Equals(assetId,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(declarations.Length!=1 || A(declarations[0],"type") is not ("Jpeg" or "Png" or "Gif" or "Bmp" or "Tiff" or "Emf" or "Wmf"))return null;
        var part=NamedImageResource(assetId);
        if(part==null && _assetChecksums.ContainsKey(assetId))
        {
            lock(_mediaGate){if(!_imageIndexBuilt)BuildImageIndex();part=_resolvedAssets.GetValueOrDefault(assetId);}
        }
        if(part==null || !_entrySizes.TryGetValue(part,out var size) || size>64*1024*1024 || !IsImage(part))return null;
        var relationshipPart=RelationshipPart(sourcePart);if(!_entrySizes.ContainsKey(relationshipPart))return null;
        var root=GetPart(relationshipPart).Current(_edits).Root!;
        if(root.Name!=XName.Get("Relationships",RelationshipsNamespace))return null;
        var relationshipIds = root.Elements().Attributes("Id").Select(attribute => attribute.Value).ToArray();
        if (relationshipIds.Length != root.Elements().Count() || relationshipIds.Any(string.IsNullOrEmpty)
            || relationshipIds.Distinct(StringComparer.Ordinal).Count() != relationshipIds.Length) return null;
        var mapping=Relationships(sourcePart);
        var matches=root.Elements().Where(e=>e.Name==XName.Get("Relationship",RelationshipsNamespace)
            && mapping.GetValueOrDefault(A(e,"Id"))==part && (A(e,"TargetMode").Length==0 || A(e,"TargetMode")=="Internal")
            && A(e,"Type") is "media" or "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image").ToArray();
        if(matches.Length==0 || matches.Any(e=>e.HasElements || e.Attributes().Any(a=>!a.IsNamespaceDeclaration && (a.Name.Namespace!=XNamespace.None || a.Name.LocalName is not ("Id" or "Type" or "Target" or "TargetMode")))))return null;
        var bytes=GetMediaBytes(part);if(bytes==null)return null;
        if(_assetChecksums.TryGetValue(assetId,out var md5) && !Convert.ToHexString(MD5.HashData(bytes)).Equals(md5,StringComparison.OrdinalIgnoreCase))return null;
        return new(assetId,part,HashImageBytes(bytes),HashImageBytes(Encoding.UTF8.GetBytes(declarations[0].ToString(SaveOptions.DisableFormatting))),A(matches[0],"Type"));
    }

    private IReadOnlyList<StoryClipboardImage> CaptureClipboardImages(XElement[] nodes,string part)
    {
        var images=new List<StoryClipboardImage>();
        foreach(var asset in ClipboardAssetIds(nodes))if(CurrentClipboardImage(asset,part) is {} image)images.Add(image);
        return images;
    }

    private bool ClipboardNeedsImageTransfer(StoryObjectClipboard data)
    {
        if(data.HasPartResources)return true;
        var ids=Relationships(data.SourcePart).Keys.ToArray();
        return data.Nodes.SelectMany(n=>n.DescendantsAndSelf()).Attributes().Any(a=>!a.IsNamespaceDeclaration && ids.Contains(a.Value,StringComparer.Ordinal))
            || data.Nodes.SelectMany(n=>n.DescendantNodes().OfType<XText>()).Any(t=>ids.Any(id=>t.Value.Contains(id,StringComparison.Ordinal)));
    }

    private void ValidateClipboardImages(StoryObjectClipboard data,bool force)
    {
        if(!ReferenceEquals(_imageClipboardModels,Slides)){_validatedImageClipboards.Clear();_imageClipboardModels=Slides;}
        if(!force && _validatedImageClipboards.Contains(data))return;
        if(data.Images.Count is <1 or >5000 || data.Images.Any(i=>i==null) || data.Images.Select(i=>i.AssetId).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=data.Images.Count)
            throw new NotSupportedException("Copy these pictures again to capture their mapped image resources.");
        var assets=ClipboardAssetIds(data.Nodes).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(!assets.SetEquals(data.Images.Select(i=>i.AssetId)))throw new NotSupportedException("Some clipboard image resources are not mapped for slide transfer.");
        foreach(var node in data.Nodes)
        {
            if(node.Name.LocalName is "pic" or "picture" or "image" && !ClipboardAssetIds([node]).Any())
                throw new NotSupportedException("This picture uses an unmapped relationship reference.");
            foreach(var a in node.DescendantsAndSelf().Attributes().Where(a=>!a.IsNamespaceDeclaration && a.Value.Length>0))
                if(a.Name.LocalName is "embed" or "relId" || a.Name.NamespaceName.Contains("relationships",StringComparison.Ordinal)
                    || Relationships(data.SourcePart).ContainsKey(a.Value))
                    throw new NotSupportedException("Literal picture relationship references need a separate remapping contract.");
        }
        var sourceRelationshipIds=Relationships(data.SourcePart).Keys.ToArray();
        if(data.Nodes.SelectMany(n=>n.DescendantNodes().OfType<XText>()).Any(t=>sourceRelationshipIds.Any(id=>t.Value.Contains(id,StringComparison.Ordinal))))
            throw new NotSupportedException("Embedded picture relationship references are not mapped for transfer.");
        ValidateClipboardImageVersions(data);
        if(_validatedImageClipboards.Count>=16)_validatedImageClipboards.Clear();_validatedImageClipboards.Add(data);
    }

    private void ValidateClipboardImageVersions(StoryObjectClipboard data)
    {
        foreach(var image in data.Images)
        {
            if(image.AssetId==null || image.PartName==null || image.MediaHash==null || image.DeclarationHash==null || image.RelationshipType==null
                || !image.PartName.StartsWith("story/media/",StringComparison.Ordinal))throw new InvalidDataException("Invalid clipboard image binding.");
            var current=CurrentClipboardImage(image.AssetId,data.SourcePart);
            if(current!=image)throw new NotSupportedException("An image or its declaration changed since Copy. Copy the current objects again before transferring them.");
        }
    }

    private void ApplyClipboardImageRelationships(StoryObjectClipboard data,string targetPart)
    {
        var name=RelationshipPart(targetPart);
        XNamespace ns=RelationshipsNamespace;
        var exists=_entrySizes.ContainsKey(name);
        var part=exists?GetPart(name):null;
        var xml=exists?new LexicalXml(part!.PatchedText(_edits)):new LexicalXml("<?xml version=\"1.0\" encoding=\"utf-8\"?><Relationships xmlns=\""+RelationshipsNamespace+"\"/>");
        var root=xml.Document.Root!;
        if(root.Name!=ns+"Relationships" || root.Elements().Any(n=>n.Name!=ns+"Relationship"))throw new NotSupportedException("The target relationship namespace is not mapped.");
        var used=root.Elements().Select(e=>A(e,"Id")).ToHashSet(StringComparer.Ordinal);
        if(used.Contains("") || used.Count!=root.Elements().Count())throw new NotSupportedException("The target has ambiguous relationship identities.");
        var current=Relationships(targetPart);
        var added=new List<string>();
        foreach(var image in data.Images.DistinctBy(i=>i.PartName,StringComparer.Ordinal))
        {
            if(root.Elements().Any(e=>current.GetValueOrDefault(A(e,"Id"))==image.PartName && A(e,"Type")==image.RelationshipType && (A(e,"TargetMode").Length==0 || A(e,"TargetMode")=="Internal")))continue;
            string id;do{id="R"+Guid.NewGuid().ToString("N")[..16];}while(!used.Add(id));
            var relationship=new XElement(ns+"Relationship",new XAttribute("Type",image.RelationshipType),new XAttribute("Target","/"+string.Join("/",image.PartName.Split('/').Select(Uri.EscapeDataString))),new XAttribute("Id",id));
            added.Add(relationship.ToString(SaveOptions.DisableFormatting));
        }
        if(added.Count==0)return;
        var changed=LexicalXml.Apply(xml.Text,[xml.AppendChild(root,string.Concat(added))]);
        var bytes=part!=null?part.Encode(changed):new UTF8Encoding(false).GetBytes(changed);
        ApplyPackageChanges(exists?new Dictionary<string,byte[]>{{name,bytes}}:new Dictionary<string,byte[]>(),
            exists?new Dictionary<string,byte[]>():new Dictionary<string,byte[]>{{name,bytes}},[]);
    }
}
