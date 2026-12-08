using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var projectRoot=Path.GetFullPath(args.Length>0?args[0]:Environment.CurrentDirectory);var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"StoryCanvasClipboardChecks"));var temporary=Path.Combine(allowed,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temporary);
var cases=new List<object>();var corpus=new List<object>();var failures=0;var serial=0;
const string One="story/slides/one.xml",Two="story/slides/two.xml",A="11111111-1111-4111-8111-111111111111",B="22222222-2222-4222-8222-222222222222",L="33333333-3333-4333-8333-333333333333";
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

Check("Copy is an immutable selected snapshot with no history or source changes",()=>
{
    var p=Open();var data=p.CopyObjects([Item(p,A)]);Require(data.ObjectCount==1 && data.PlainText=="Captured Alpha" && !p.CanUndo && !p.IsDirty,"Copy changed source/history or text");
    p.UpdateText(Item(p,A),"Later source edit");var roundtrip=p.ReadObjectClipboard(data.ToJson());var pasted=p.PasteObjects(roundtrip,Slide(p,One)).Single();
    Require(pasted.Text=="Captured Alpha" && Item(p,A).Text=="Later source edit" && pasted.Id!=A,"Clipboard was a live model reference");
    p.UpdateText(pasted,"Independent paste");Require(Item(p,A).Text=="Later source edit","Pasted text edited original");p.Undo();p.Undo();p.Undo();Exact(p);
});
Check("Cross-slide paste expands an empty source list and preserves namespace ownership",()=>
{
    var p=Open();var original=p.GetPackagePartBytes(One);var data=p.CopyObjects([Item(p,B),Item(p,A)]);var added=p.PasteObjects(data,Slide(p,Two));
    Require(added.Count==2 && added[0].Name=="Alpha copy" && added[0].X==30 && added[0].Y==40 && added[1].X==270,"Cross-slide copy geometry/order wrong");
    var target=XDocument.Parse(Xml(p,Two));var node=target.Descendants().Single(e=>e.Attribute("g")?.Value==added[0].Id);
    Require(node.Name.NamespaceName=="" && node.Elements().Single(e=>e.Name.LocalName=="opaque").Attribute(XName.Get("owner","urn:test:ref"))!.Value==added[0].Id,"Inherited namespaces were rebound to target");
    Require(Xml(p,Two).Contains("keep = 'exact'") && Xml(p,Two).Contains("<unknown keep = 'unchanged'/>") && p.GetPackagePartBytes(One).AsSpan().SequenceEqual(original),"Paste rewrote source/unknown metadata");
    Require(StoryProject.Open(Save(p)).Slides.Single(s=>s.PartName==Two).Objects.Count==2,"Cross-slide paste did not reopen");p.Undo();Require(!p.CanUndo && p.PendingChanges==0,"Paste was not one Undo action");Exact(p);p.Redo();Require(Item(p,added[0].Id).Text=="Captured Alpha","Redo changed new identities");
});
Check("Cross-layer paste addresses only the chosen target layer",()=>
{
    var p=Open();var data=p.CopyObjects([Item(p,A)]);var copied=p.PasteObjects(data,Slide(p,Two),L,0,0).Single();
    Require(copied.LayerId==L && copied.X==10 && Slide(p,Two).Objects.Count==0 && Slide(p,Two).Layers.Single().Objects.Count==1,"Paste crossed layer ownership");p.Undo();Exact(p);
});
Check("Cut and paste preserve distinct one-action history and the original object name",()=>
{
    var p=Open();var data=p.CopyObjects([Item(p,A)],true);p.RunTransaction(()=>p.DeleteObjects([Item(p,A)]));Require(data.IsCut && Slide(p,One).Objects.Count==1,"Cut preparation/deletion failed");
    var pasted=p.PasteObjects(data,Slide(p,Two),"",0,0).Single();Require(pasted.Name=="Alpha" && pasted.X==10 && pasted.Id!=A,"Cut paste changed name/position or reused live identity");
    p.Undo();Require(Slide(p,Two).Objects.Count==0 && Slide(p,One).Objects.Count==1,"Paste Undo also undid Cut");p.Undo();Require(!p.CanUndo && Item(p,A).Text=="Captured Alpha","Cut Undo failed");Exact(p);
});
Check("Clipboard transport failure rolls back cut source and retains the Redo branch",()=>
{
    var p=Open();p.UpdateText(Item(p,A),"Redo");p.Undo();Reject(()=>p.RunTransaction(()=>{p.DeleteObjects([Item(p,A)]);throw new InvalidOperationException("Clipboard sharing failure");}));
    Require(p.CanRedo && p.PendingChanges==0 && Item(p,A).Text=="Captured Alpha","Failed cut lost source/history");p.Redo();Require(Item(p,A).Text=="Redo","Failed cut lost Redo");
});
Check("Picture resources can paste within their part and reject untransferred cross-slide links",()=>
{
    var first=First.Replace("<rect ","<pic assetG='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa' ").Replace("</rect>","</pic>");var p=Open(first);var data=p.CopyObjects([Item(p,B)]);
    Require(p.CanPasteObjects(data,Slide(p,One)) && !p.CanPasteObjects(data,Slide(p,Two)),"Picture relationship boundary missing");Reject(()=>p.PasteObjects(data,Slide(p,Two)));Require(!p.CanUndo && p.PendingChanges==0,"Rejected picture transfer partly applied");
    var copy=p.PasteObjects(data,Slide(p,One)).Single();Require(copy.Kind=="pic" && Xml(p,One).Contains("assetG='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'"),"Shared picture resource changed");p.Undo();Exact(p);
});
Check("Foreign sessions and stale/foreign targets cannot receive clipboard data",()=>
{
    var p=Open();var foreign=StoryProject.Open(p.FilePath);var data=p.CopyObjects([Item(p,A)]);var imported=foreign.ReadObjectClipboard(data.ToJson());
    Require(!foreign.CanPasteObjects(imported,Slide(foreign,Two)) && !p.CanPasteObjects(data,Slide(foreign,Two)),"Foreign target/session accepted");Reject(()=>foreign.PasteObjects(imported,Slide(foreign,Two)));Reject(()=>p.PasteObjects(data,Slide(foreign,Two)));Require(!p.CanUndo && !foreign.CanUndo,"Foreign clipboard mutated source");
});
Check("Malformed clipboard versions, source XML, duplicate identities and unsafe paths reject",()=>
{
    var p=Open();var raw=p.CopyObjects([Item(p,A)]).ToJson();
    foreach(var bad in new[]{"{}","[]",raw.Replace("\"version\":1","\"version\":2"),raw.Replace("story/slides/one.xml","../escape.xml")})Reject(()=>p.ReadObjectClipboard(bad));
    using var parsed=JsonDocument.Parse(raw);var xml=parsed.RootElement.GetProperty("xml").GetString()!;var node=XDocument.Parse(xml).Root!.Elements().Single().ToString(SaveOptions.DisableFormatting);
    var duplicate=JsonSerializer.Serialize(new{format="StoryCanvas.Objects",version=1,project=parsed.RootElement.GetProperty("project").GetGuid(),part=One,xml="<objects>"+node+node+"</objects>",text="",cut=false});Reject(()=>p.ReadObjectClipboard(duplicate));Require(!p.CanUndo,"Invalid clipboard changed project");
    foreach(var badXml in new[]{"<!DOCTYPE objects [<!ENTITY x 'blocked'>]><objects>&x;</objects>",xml.Replace("<textBox ","<group ").Replace("</textBox>","</group>"),"<objects><textBox>"})
        Reject(()=>p.ReadObjectClipboard(JsonSerializer.Serialize(new{format="StoryCanvas.Objects",version=1,project=parsed.RootElement.GetProperty("project").GetGuid(),part=One,xml=badXml,text="",cut=false})));
});
Check("Clipboard payload and serialized escaping limits are checked before modifying source",()=>
{
    var p=Open();Reject(()=>p.ReadObjectClipboard(new string('x',8*1024*1024+1)));
    var large=Open(First.Replace("unknown <data>",new string('\u00e9',1_500_000)));Reject(()=>large.CopyObjects([Item(large,A)]));Require(!large.CanUndo && large.PendingChanges==0,"Oversized copy modified source");
});
Check("UTF-16 target encoding and unknown XML survive paste and exact Undo",()=>
{
    var enc=new UnicodeEncoding(false,true,true);var second=Second.Replace("encoding='utf-8'","encoding='utf-16'");var p=Open(extras:new Dictionary<string,byte[]>{{Two,enc.GetPreamble().Concat(enc.GetBytes(second)).ToArray()}});
    var copy=p.PasteObjects(p.CopyObjects([Item(p,A)]),Slide(p,Two)).Single();var bytes=p.GetPackagePartBytes(Two);Require(bytes.AsSpan().StartsWith(new byte[]{255,254}) && enc.GetString(bytes,2,bytes.Length-2).Contains("<unknown keep = 'unchanged'/>"),"Paste normalized target encoding/payload");Require(StoryProject.Open(Save(p)).Slides.Single(s=>s.PartName==Two).Objects.Single().Id==copy.Id,"UTF-16 paste failed reopen");p.Undo();Exact(p);
});
Check("Missing layer, invalid offsets and unresolved target ownership preserve source and Redo",()=>
{
    var p=Open();var data=p.CopyObjects([Item(p,A)]);p.UpdateText(Item(p,A),"Redo");p.Undo();Reject(()=>p.PasteObjects(data,Slide(p,Two),"missing"));Reject(()=>p.PasteObjects(data,Slide(p,Two),"",double.PositiveInfinity,0));Reject(()=>p.PasteObjects(data,Slide(p,Two),"",99999,0));Require(p.CanRedo && p.PendingChanges==0,"Rejected paste changed history");
    var bad=Open(second:Second.Replace("<shapeLst />","<shapeLst><group g='group' zOrder='0'><childLst><g>missing</g></childLst></group></shapeLst>"));var own=bad.CopyObjects([Item(bad,A)]);Require(!bad.CanPasteObjects(own,Slide(bad,Two)),"Unresolved target ownership exposed paste");Reject(()=>bad.PasteObjects(own,Slide(bad,Two)));Require(!bad.CanUndo,"Invalid target partly changed");
});
Check("A namespace URI that resembles an owned GUID remains namespace data",()=>
{
    var p=Open(First.Replace("<sld ","<sld xmlns='"+A+"' "));var data=p.CopyObjects([Item(p,A)]);var added=p.PasteObjects(data,Slide(p,Two)).Single();var doc=XDocument.Parse(Xml(p,Two));var node=doc.Descendants().Single(e=>e.Attribute("g")?.Value==added.Id);Require(node.Name.NamespaceName==A && added.Id!=A,"Namespace URI was rewritten as an object reference");p.Undo();p.DeleteObjects([Item(p,A)]);Require(Slide(p,One).Objects.Count==1,"Namespace declaration falsely acted as an object reference");p.Undo();Exact(p);
});
Check("Unmapped encoded and resource aliases cannot be prepared for a destructive Cut",()=>
{
    var p=Open(First.Replace("unknown <data>",A));Reject(()=>p.CopyObjects([Item(p,A)],true));Require(!p.CanUndo,"Encoded-reference cut preparation changed source");
    var q=Open(First.Replace("name='Alpha'","assetG='"+A+"' name='Alpha'"));Reject(()=>q.CopyObjects([Item(q,A)],true));Require(!q.CanUndo,"Resource alias cut preparation changed source");
});
if(!args.Contains("--fixtures-only"))
{
    using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot,"docs/corpus-v05-check-results.json"),Encoding.UTF8));
    foreach(var c in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c=>c.GetProperty("Status").GetString()=="passed"))
    {
        var source=CorpusPaths.Resolve(c.GetProperty("File").GetString()!);Check("Clipboard corpus: "+Path.GetFileName(source),()=>
        {
            var hash=Hash(source);var p=StoryProject.Open(source);var scope=p.Slides.SelectMany(s=>new[]{(Slide:s,Layer:"",Objects:s.Objects)}.Concat(s.Layers.Select(l=>(Slide:s,Layer:l.Id,Objects:l.Objects)))).First(s=>s.Objects.Any(o=>p.CanDuplicateObjects([o])));
            var item=scope.Objects.First(o=>p.CanDuplicateObjects([o]));var data=p.ReadObjectClipboard(p.CopyObjects([item]).ToJson());
            var target=p.Slides.FirstOrDefault(s=>s.PartName!=scope.Slide.PartName && p.CanPasteObjects(data,s)) ?? scope.Slide;var layer=target.PartName==scope.Slide.PartName?scope.Layer:"";
            var copied=p.PasteObjects(data,target,layer).Single();Require(Math.Abs(copied.X-item.X-20)<.000001 && copied.Text==item.Text && copied.Id!=item.Id,"Corpus clipboard copy differs");
            var reopened=StoryProject.Open(Save(p));Require(reopened.Slides.Single(s=>s.PartName==target.PartName).Objects.Concat(reopened.Slides.Single(s=>s.PartName==target.PartName).Layers.SelectMany(l=>l.Objects)).Any(o=>o.Id==copied.Id && o.Text==item.Text),"Corpus pasted object failed reopen");
            p.Undo();Require(!p.CanUndo && p.PendingChanges==0,"Corpus paste Undo failed");Exact(p);Require(Hash(source)==hash,"Original corpus source changed");corpus.Add(new{file=Path.GetFileName(source),cross_slide=target.PartName!=scope.Slide.PartName});
        });
    }
}
var report=new{timestamp_utc=DateTimeOffset.UtcNow,core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=cases.Count-failures,failed=failures,cases,corpus,limitations="Versioned selected-object clipboard within one project session. Picture/resource objects stay in their source part until relationship transfer is mapped. Native OS clipboard transport and native Storyline acceptance are separate from Core checks."};
CorpusPaths.WriteAllText(Path.Combine(projectRoot,"docs/object-clipboard-v012-check-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),Encoding.UTF8);Console.WriteLine(JsonSerializer.Serialize(new{report.passed,report.failed,errors=cases.Where(c=>(bool)c.GetType().GetProperty("passed")!.GetValue(c)! == false),corpus}));
if(failures==0){if(!Path.GetFullPath(temporary).StartsWith(allowed+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Unsafe clipboard fixture cleanup");Directory.Delete(temporary,true);}return failures==0?0:1;
