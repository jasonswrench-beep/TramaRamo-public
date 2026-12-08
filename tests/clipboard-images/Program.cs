using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var projectRoot=Path.GetFullPath(args.Length>0?args[0]:Environment.CurrentDirectory);var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"StoryCanvasClipboardImages"));var temporary=Path.Combine(allowed,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temporary);
var cases=new List<object>();var corpus=new List<object>();var failures=0;var serial=0;
const string One="story/slides/one.xml",Two="story/slides/two.xml",A="11111111-1111-4111-8111-111111111111",L="33333333-3333-4333-8333-333333333333";
const string First="<?xml version='1.0' encoding='utf-8'?>\r\n<sld xmlns:q='urn:test:ref' g='one' name='One'><shapeLst><textBox g='11111111-1111-4111-8111-111111111111' verG='44444444-4444-4444-8444-444444444444' name='Alpha' zOrder='0' state='7'><tmProps g='55555555-5555-4555-8555-555555555555' verG='66666666-6666-4666-8666-666666666666' visible='true'/><loc l='10' t='20' r='210' b='80'/><text>Captured Alpha</text><plain>Captured Alpha</plain><opaque q:owner='11111111-1111-4111-8111-111111111111' keep = 'exact'><![CDATA[unknown <data>]]></opaque></textBox><rect g='22222222-2222-4222-8222-222222222222' name='Beta' zOrder='1'><loc l='250' t='30' r='350' b='90'/></rect></shapeLst></sld>";
const string Second="<?xml version='1.0' encoding='utf-8'?>\n<sld xmlns='urn:other-target' g='two' name='Two'><shapeLst /><sldLayerLst><sldLayer g='33333333-3333-4333-8333-333333333333' name='Layer'><shapeLst/></sldLayer></sldLayerLst><unknown keep = 'unchanged'/></sld>";
byte[] Bytes(string text)=>Encoding.UTF8.GetBytes(text);
void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
void Check(string name,Action action){try{action();cases.Add(new{name,passed=true});}catch(Exception e){failures++;cases.Add(new{name,passed=false,detail=e.ToString()});}}
void Reject(Action action){try{action();}catch(Exception e)when(e is ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException or JsonException or System.Xml.XmlException or KeyNotFoundException or FormatException){return;}throw new Exception("Expected rejection");}
string Hash(string path){using var s=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(s));}
StoryProject Open(string first=First,string second=Second,Dictionary<string,byte[]>? extras=null)
{
    var path=Path.Combine(temporary,"source-"+(++serial)+".story");var parts=new Dictionary<string,byte[]>{{"story/story.xml",Bytes("<story><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId><sldId>r2</sldId></sldIdLst></scene></sceneLst></story>")},{"story/_rels/story.xml.rels",Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Type='urn:test:slide' Target='slides/one.xml'/><Relationship Id='r2' Type='urn:test:slide' Target='slides/two.xml'/></Relationships>")},{One,Bytes(first)},{Two,Bytes(second)},{"unknown.bin",[0,255,42]}};
    if(extras!=null)foreach(var p in extras)parts[p.Key]=p.Value;
    using(var z=ZipFile.Open(path,ZipArchiveMode.Create))foreach(var p in parts){var e=z.CreateEntry(p.Key,CompressionLevel.NoCompression);using var s=e.Open();s.Write(p.Value);}return StoryProject.Open(path);
}
StorySlide Slide(StoryProject p,string part)=>p.Slides.Single(s=>s.PartName==part);
StoryObject Item(StoryProject p,string id)=>p.Slides.SelectMany(s=>s.Objects.Concat(s.Layers.SelectMany(l=>l.Objects))).Single(o=>o.Id==id);
string Xml(StoryProject p,string part)=>Encoding.UTF8.GetString(p.GetPackagePartBytes(part));
string Save(StoryProject p){var path=Path.Combine(temporary,"saved-"+(++serial)+".story");p.SaveCopy(path);return path;}
void Exact(StoryProject p)=>Require(Hash(Save(p))==Hash(p.FilePath),"Original bytes were not restored");

const string Asset="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",Media="story/media/R6PRpcv9Xzx4.png",TargetRels="story/slides/_rels/two.xml.rels",SourceRels="story/slides/_rels/one.xml.rels";
byte[] ImageBytes()=>Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aZ7sAAAAASUVORK5CYII=");
string Rels(string body)=>"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>"+body+"</Relationships>";
StoryProject Pictures(string? targetRels=null,string? sourceRels=null,string? second=null,bool checksummed=false)
{
    var image=ImageBytes();var checksum=checksummed?"<md5Checksum><stream>"+Convert.ToHexString(MD5.HashData(image))+"</stream></md5Checksum>":"";
    var story="<story><propLst><sz w='720' h='540'/></propLst><mediaLst><media g='"+Asset+"' type='Png'>"+checksum+"</media></mediaLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId><sldId>r2</sldId></sldIdLst></scene></sceneLst></story>";
    var extras=new Dictionary<string,byte[]>{{"story/story.xml",Bytes(story)},{SourceRels,Bytes(sourceRels??Rels("<Relationship Id='media-source' Type='media' Target='/"+Media+"'/>"))},{Media,image}};
    if(targetRels!=null)extras[TargetRels]=Bytes(targetRels);
    var first=First.Replace("<textBox ","<pic assetG='"+Asset+"' ").Replace("</textBox>","</pic>");
    return Open(first,second??Second,extras);
}
Check("Image paste adds a target relationship without duplicating media and undoes the complete action",()=>
{
    var p=Pictures();var original=p.GetPackagePartBytes(Media);var count=p.EntryCount;var source=p.GetPackagePartBytes(One);var data=p.ReadObjectClipboard(p.CopyObjects([Item(p,A)]).ToJson());
    Require(p.CanPasteObjects(data,Slide(p,Two)),"Mapped picture transfer is still disabled");var added=p.PasteObjects(data,Slide(p,Two)).Single();
    Require(added.Kind=="pic" && added.ImagePartName==Media && p.EntryCount==count+1 && p.GetPackagePartBytes(Media).SequenceEqual(original) && p.GetPackagePartBytes(One).SequenceEqual(source),"Image/relationship ownership differs or source media changed");
    var relation=XDocument.Parse(Xml(p,TargetRels)).Root!.Elements().Single();Require(relation.Attribute("Target")?.Value=="/"+Media && relation.Attribute("Type")?.Value=="media","Image relationship is incorrect");
    var saved=StoryProject.Open(Save(p));Require(Item(saved,added.Id).ImagePartName==Media && saved.GetMediaBytes(Media)!.SequenceEqual(original),"Transferred picture failed reopen");
    p.Undo();Require(p.EntryCount==count && !p.CanUndo && p.PendingChanges==0,"Image relationship and object need multiple Undo steps");Exact(p);p.Redo();Require(Item(p,added.Id).ImagePartName==Media,"Redo lost picture identity or relationship");
});
Check("Existing target relationships and unknown metadata are preserved without duplicate links",()=>
{
    var rel=Rels("<Relationship Id='existing' Type='media' Target='../media/R6PRpcv9Xzx4.png'/>");var p=Pictures(targetRels:rel);var before=p.GetPackagePartBytes(TargetRels);var data=p.CopyObjects([Item(p,A)]);
    p.PasteObjects(data,Slide(p,Two));p.PasteObjects(data,Slide(p,Two));Require(p.GetPackagePartBytes(TargetRels).SequenceEqual(before),"Existing media relationship was duplicated or rewritten");
});
Check("Target relationship IDs, namespaces, encoding and source lexical bytes survive new links",()=>
{
    var p=Pictures(targetRels:Rels("<Relationship Id='kept' Type='unknown' Target='/unknown.bin' custom = 'exact'/><!--retain-->") );var added=p.PasteObjects(p.CopyObjects([Item(p,A)]),Slide(p,Two)).Single();
    Require(Xml(p,TargetRels).Contains("custom = 'exact'") && Xml(p,TargetRels).Contains("<!--retain-->"),"Target unknown relationship metadata was normalized");
    var root=XDocument.Parse(Xml(p,TargetRels)).Root!;Require(root.Elements().Select(e=>e.Attribute("Id")?.Value).Distinct().Count()==2 && root.Elements().All(e=>e.Name.Namespace==root.Name.Namespace),"New relationship identity/namespace wrong");
    Require(Item(StoryProject.Open(Save(p)),added.Id).ImagePartName==Media,"Target link failed reopen");
});
Check("A target layer uses its owning slide relationships and preserves base objects",()=>
{
    var p=Pictures();var added=p.PasteObjects(p.CopyObjects([Item(p,A)]),Slide(p,Two),L).Single();Require(added.LayerId==L && added.ImagePartName==Media && Slide(p,Two).Objects.Count==0,"Picture transfer crossed layer ownership");p.Undo();Exact(p);
});
Check("Checksum-backed resources are independently verified during copy and transfer",()=>
{
    var p=Pictures(checksummed:true);var added=p.PasteObjects(p.CopyObjects([Item(p,A)]),Slide(p,Two)).Single();Require(added.ImagePartName=="asset:"+Asset && p.GetMediaBytes(added.ImagePartName)!.SequenceEqual(ImageBytes()),"Checksum-backed image changed");p.Undo();Exact(p);
});
Check("Changed media or declarations invalidate snapshots without losing applied edits and Redo",()=>
{
    foreach(var metadata in new[]{false,true})
    {
        var p=Pictures();var data=p.CopyObjects([Item(p,A)]);var part=metadata?"story/story.xml":Media;var value=metadata?Bytes(Xml(p,part).Replace("type='Png'","type='Jpeg'")):new byte[]{1,2,3};
        p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,value}},new Dictionary<string,byte[]>(),[]);var before=p.PendingChanges;
        Require(!p.CanPasteObjects(data,Slide(p,Two)),"Stale resource snapshot accepted");Reject(()=>p.PasteObjects(data,Slide(p,Two)));Require(p.PendingChanges==before && Slide(p,Two).Objects.Count==0,"Stale resource failure changed target");p.Undo();Exact(p);
    }
});
Check("Unmapped literal IDs, missing assets and tampered image bindings cannot transfer",()=>
{
    var p=Pictures();var data=p.CopyObjects([Item(p,A)]);var raw=data.ToJson();
    var bad=p.ReadObjectClipboard(raw.Replace("R6PRpcv9Xzx4.png","other.png"));Reject(()=>p.PasteObjects(bad,Slide(p,Two)));Require(!p.CanUndo,"Forged resource binding changed project");
    var foreign=Pictures(sourceRels:Rels("<Relationship Id='media-source' Type='media' Target='https://example.invalid/image.png' TargetMode='External'/>"));var unknown=foreign.CopyObjects([Item(foreign,A)]);Require(!foreign.CanPasteObjects(unknown,Slide(foreign,Two)),"External media relationship accepted");
    var first=Encoding.UTF8.GetString(p.GetPackagePartBytes(One)).Replace("name='Alpha'","embed='media-source' name='Alpha'");p.ApplyPackageChanges(new Dictionary<string,byte[]>{{One,Bytes(first)}},new Dictionary<string,byte[]>(),[]);var literal=p.CopyObjects([Item(p,A)]);Reject(()=>p.PasteObjects(literal,Slide(p,Two)));var local=p.PasteObjects(literal,Slide(p,One)).Single();Require(local.ImagePartName==Media,"Mapped image versions must not forbid an unchanged same-part literal relationship");p.Undo();
    var custom=first.Replace("assetG='"+Asset+"' ","").Replace("embed='media-source'","custom='media-source'").Replace("<pic ","<shape ").Replace("</pic>","</shape>");
    p.ApplyPackageChanges(new Dictionary<string,byte[]>{{One,Bytes(custom)}},new Dictionary<string,byte[]>(),[]);var alias=p.CopyObjects([Item(p,A)]);Require(!p.CanPasteObjects(alias,Slide(p,Two)),"An unknown resource alias was treated as resource-free text/shape content");Reject(()=>p.PasteObjects(alias,Slide(p,Two)));
});
Check("Failure after relationship planning restores the target catalog and the Redo branch",()=>
{
    var p=Pictures();var data=p.CopyObjects([Item(p,A)]);p.UpdateText(Item(p,A),"Redo");p.Undo();var count=p.EntryCount;
    Reject(()=>p.PasteObjects(data,Slide(p,Two),"",100000,0));Require(p.EntryCount==count && p.CanRedo && !p.CanUndo && p.PendingChanges==0,"Failed image paste leaked a relationship or history");p.Redo();Require(Item(p,A).Text=="Redo","Failed image paste lost Redo");
});
Check("Image Cut/Paste keeps separate atomic actions and retains shared source media",()=>
{
    var p=Pictures();var data=p.CopyObjects([Item(p,A)],true);p.DeleteObjects([Item(p,A)]);var copied=p.PasteObjects(data,Slide(p,Two),"",0,0).Single();
    Require(copied.X==10 && copied.ImagePartName==Media && p.GetMediaBytes(Media)!.SequenceEqual(ImageBytes()),"Cut paste changed location/shared image");
    p.Undo();Require(Slide(p,Two).Objects.Count==0 && Slide(p,One).Objects.Count==1,"Paste Undo also undid Cut");p.Undo();Exact(p);
});
Check("UTF16 relationship parts retain their encoding and untouched records",()=>
{
    var p=Pictures(targetRels:Rels("<!--retain-->"));var enc=new UnicodeEncoding(false,true);var xml="<?xml version='1.0' encoding='utf-16'?>"+Rels("<!--retain-->");
    p.ApplyPackageChanges(new Dictionary<string,byte[]>{{TargetRels,enc.GetPreamble().Concat(enc.GetBytes(xml)).ToArray()}},new Dictionary<string,byte[]>(),[]);
    var copied=p.PasteObjects(p.CopyObjects([Item(p,A)]),Slide(p,Two)).Single();var bytes=p.GetPackagePartBytes(TargetRels);
    Require(bytes.AsSpan().StartsWith(new byte[]{255,254}) && enc.GetString(bytes,2,bytes.Length-2).Contains("<!--retain-->"),"Relationship encoding/unknown records normalized");
    Require(Item(StoryProject.Open(Save(p)),copied.Id).ImagePartName==Media,"UTF16 relationship paste failed reopen");p.Undo();p.Undo();Exact(p);
});
Check("New relationship targets encode URI-reserved media filenames",()=>
{
    var p=Pictures(checksummed:true);const string renamed="story/media/image #1.png";
    p.ApplyPackageChanges(new Dictionary<string,byte[]>{{SourceRels,Bytes(Rels("<Relationship Id='media-source' Type='media' Target='/story/media/image%20%231.png'/>"))}},new Dictionary<string,byte[]>{{renamed,ImageBytes()}},new[]{Media});
    var added=p.PasteObjects(p.CopyObjects([Item(p,A)]),Slide(p,Two)).Single();var relation=XDocument.Parse(Xml(p,TargetRels)).Root!.Elements().Single();
    Require(relation.Attribute("Target")?.Value=="/story/media/image%20%231.png","Relationship target is not a valid encoded package URI");
    Require(StoryProject.Open(Save(p)).GetMediaBytes(added.ImagePartName!)!.SequenceEqual(ImageBytes()),"Encoded media filename failed reopen");
});
Check("Malformed serialized resource bindings reject during clipboard decoding",()=>
{
    var p=Pictures();var raw=p.CopyObjects([Item(p,A)]).ToJson();
    foreach(var bad in new[]{raw.Replace("\"PartName\":\""+Media+"\"","\"PartName\":null"),raw.Replace("\"RelationshipType\":\"media\"","\"RelationshipType\":\"external\"")})Reject(()=>p.ReadObjectClipboard(bad));
    Require(!p.CanUndo,"Malformed resource metadata changed source/history");
});
Check("Unknown target relationship namespaces reject atomically",()=>
{
    var p=Pictures(targetRels:"<Relationships xmlns='urn:unmapped'/>");var data=p.CopyObjects([Item(p,A)]);Reject(()=>p.PasteObjects(data,Slide(p,Two)));Require(!p.CanUndo && Slide(p,Two).Objects.Count==0,"Rejected target relationships partly changed");
});

if(!args.Contains("--fixtures-only"))
{
    using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot,"docs/corpus-v05-check-results.json"),Encoding.UTF8));
    foreach(var c in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c=>c.GetProperty("Status").GetString()=="passed"))
    {
        var source=CorpusPaths.Resolve(c.GetProperty("File").GetString()!);Check("Image transfer corpus: "+Path.GetFileName(source),()=>
        {
            var hash=Hash(source);var p=StoryProject.Open(source);StoryObjectClipboard? chosen=null;StorySlide? target=null;StoryObject? item=null;
            foreach(var candidate in p.Slides.SelectMany(s=>s.Objects.Concat(s.Layers.SelectMany(l=>l.Objects))).Where(o=>o.Kind is "pic" or "picture" or "image" && p.CanDuplicateObjects([o])).Take(20))
            {
                var data=p.CopyObjects([candidate]);target=p.Slides.FirstOrDefault(s=>s.PartName!=candidate.PartName && p.CanPasteObjects(data,s));if(target!=null){chosen=data;item=candidate;break;}
            }
            if(chosen!=null)
            {
                var copied=p.PasteObjects(chosen,target!).Single();var before=p.GetMediaBytes(item!.ImagePartName!)!;var reopened=StoryProject.Open(Save(p));var current=Item(reopened,copied.Id);Require(current.ImagePartName!=null && reopened.GetMediaBytes(current.ImagePartName)!.SequenceEqual(before),"Transferred corpus image bytes differ");
                p.Undo();Require(!p.CanUndo && p.PendingChanges==0,"Corpus image paste was not atomic");Exact(p);
            }
            Require(Hash(source)==hash,"Original corpus changed");corpus.Add(new{file=Path.GetFileName(source),transferred=chosen!=null});
        });
    }
}
var report=new{timestamp_utc=DateTimeOffset.UtcNow,core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=cases.Count-failures,failed=failures,cases,corpus,
    limitations="Same-session registered image assets with proven source media relationships. Literal/unknown resource references, cross-project transfer and native acceptance remain separate."};
CorpusPaths.WriteAllText(Path.Combine(projectRoot,"docs/clipboard-images-v012-check-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),Encoding.UTF8);
Console.WriteLine(JsonSerializer.Serialize(new{report.passed,report.failed,errors=cases.Where(c=>(bool)c.GetType().GetProperty("passed")!.GetValue(c)! == false),transfers=corpus.Count(c=>(bool)c.GetType().GetProperty("transferred")!.GetValue(c)!)}));
if(failures==0){if(!Path.GetFullPath(temporary).StartsWith(allowed+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Unsafe cleanup");Directory.Delete(temporary,true);}return failures==0?0:1;

