using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var projectRoot=Path.GetFullPath(args.Length>0?args[0]:Environment.CurrentDirectory);var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"StoryCanvasCreationChecks"));var temporary=Path.Combine(allowed,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temporary);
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

StoryObjectCreationOptions Text(string text="New & <text>\nsecond line") => new() { Text=text, X=12.5,Y=33,Width=280,Height=120 };
Check("Creation uses independent owned IDs, exact placement, matching text and timeline metadata",()=>
{
    var p=Open();var original=p.GetPackagePartBytes(One);var added=p.CreateObject(Slide(p,Two),Text());
    Require(added.Kind=="textBox" && added.Text=="New & <text>\nsecond line" && added.X==12.5 && added.Y==33 && added.Width==280 && added.Height==120,"Created object differs from requested geometry/text");
    Require(added.IsEditableText && added.CanResizeBounds && p.CanDuplicateObjects([added]) && added.TextRuns.All(r=>r.FontFamily=="Arial" && r.FontSize==24),"Created object lacks editable explicit text defaults");
    var doc=XDocument.Parse(Xml(p,Two));var node=doc.Descendants().Single(n=>n.Attribute("g")?.Value==added.Id);
    var ids=node.DescendantsAndSelf().Attributes().Where(a=>a.Name.LocalName is "g" or "verG" && Guid.TryParse(a.Value,out var id) && id!=Guid.Empty).Select(a=>a.Value).ToArray();
    Require(ids.Length==6 && ids.Distinct().Count()==6 && node.Attribute("state")?.Value=="107271" && node.Attribute("acc")?.Value=="true","Missing fresh object/timeline IDs or explicit flags");
    Require(node.Elements().Single(e=>e.Name.LocalName=="text").Value==node.Elements().Single(e=>e.Name.LocalName=="fmtText").Value && added.StartMs==0 && added.DurationMs==5000,"Text caches or timing disagree");
    Require(p.GetPackagePartBytes(One).SequenceEqual(original),"Creation changed source slide");var copy=StoryProject.Open(Save(p));Require(Item(copy,added.Id).Text==added.Text,"New object failed reopen");
    p.Undo();Require(!p.CanUndo && p.PendingChanges==0,"Creation is not one action");Exact(p);p.Redo();Require(Item(p,added.Id).Text==added.Text,"Redo changed new object ID/content");
});
Check("Four actual factories work without a source template or external resources",()=>
{
    foreach(var type in Enum.GetValues<StoryNewObjectType>())
    {
        var p=Open();var request=Text("Label") with {Type=type};var added=p.CreateObject(Slide(p,Two),request);
        var kind=type switch{StoryNewObjectType.TextBox=>"textBox",StoryNewObjectType.Rectangle=>"rect",StoryNewObjectType.RoundedRectangle=>"roundRect",_=>"oval"};
        Require(added.Kind==kind && added.Text=="Label" && (type==StoryNewObjectType.TextBox?added.FillColor==null:added.FillColor?.EndsWith("D6EEEC")==true),"Factory kind/fill wrong");
        p.UpdateText(added,"Edited");Require(Item(p,added.Id).Text=="Edited","Created shape cannot edit text");p.Undo();p.Undo();Exact(p);
    }
});
Check("Decorative empty shapes preserve accessibility choice and become editable labels",()=>
{
    var p=Open();var added=p.CreateObject(Slide(p,Two),Text("") with{Type=StoryNewObjectType.Rectangle,IsDecorative=true});
    var node=XDocument.Parse(Xml(p,Two)).Descendants().Single(n=>n.Attribute("g")?.Value==added.Id);
    Require(node.Attribute("acc")?.Value=="false" && added.Text=="" && added.IsEditableText,"Empty decorative text owner was lost");
    p.UpdateText(added,"Label");Require(Item(p,added.Id).Text=="Label","Empty label cannot be edited");
});
Check("Target layer receives only its new object and preserves its source namespace",()=>
{
    var p=Open(second:Second.Replace("name='Layer'>","name='Layer'><tmProps min='8200'/>"));var added=p.CreateObject(Slide(p,Two),Text(),L);
    Require(added.LayerId==L && Slide(p,Two).Objects.Count==0 && added.DurationMs==8200,"New object crossed target ownership/timing");
    var node=XDocument.Parse(Xml(p,Two)).Descendants().Single(n=>n.Attribute("g")?.Value==added.Id);
    Require(node.DescendantsAndSelf().All(n=>n.Name.NamespaceName=="urn:other-target") && node.Attribute("id")?.Value=="1","Target namespaces/numeric identity wrong");p.Undo();Exact(p);
});
Check("Names and stacking are fresh and later editing/duplication/deletion remain independent",()=>
{
    var p=Open();var a=p.CreateObject(Slide(p,Two),Text());var b=p.CreateObject(Slide(p,Two),Text());Require(a.Name!=b.Name && b.ZOrder>a.ZOrder,"Generated names/stacking collide");
    p.UpdateText(a,"Independent");Require(Item(p,b.Id).Text!=Item(p,a.Id).Text,"New labels share source");
    var copy=p.DuplicateObjects([Item(p,a.Id)]).Single();p.DeleteObjects([Item(p,b.Id)]);Require(Item(p,copy.Id).Text=="Independent","New object duplicate/delete failed");
    while(p.CanUndo)p.Undo();Exact(p);
});
Check("Invalid content/geometry/style rejects before mutation and retains Redo",()=>
{
    var p=Open();p.UpdateText(Item(p,A),"Redo");p.Undo();
    foreach(var o in new[]{Text("") ,Text("\0"),Text() with{Width=0},Text() with{X=99999},Text() with{Height=double.NaN},Text() with{FontSize=double.PositiveInfinity},Text() with{TextColor="red"},Text() with{Type=(StoryNewObjectType)100},Text() with{FontFamily=""},Text() with{Name=new string('n',256)}})
        Reject(()=>p.CreateObject(Slide(p,Two),o));
    Require(p.CanRedo && !p.CanUndo && p.PendingChanges==0 && Slide(p,Two).Objects.Count==0,"Rejected factory changed history/source");p.Redo();Require(Item(p,A).Text=="Redo","Factory rejection lost Redo");
});
Check("Foreign/stale/missing-layer and ambiguous target ownership cannot partly create",()=>
{
    var p=Open();var other=StoryProject.Open(p.FilePath);Reject(()=>p.CreateObject(Slide(other,Two),Text()));Reject(()=>p.CreateObject(Slide(p,Two),Text(),"missing"));
    Require(!p.CanCreateObject(Slide(other,Two)) && !p.CanUndo,"Foreign target exposed creation");
    var bad=Open(second:Second.Replace("<shapeLst />","<shapeLst><group g='group' zOrder='0'><childLst><g>missing</g></childLst></group></shapeLst>"));
    Require(!bad.CanCreateObject(Slide(bad,Two)),"Unresolved ownership accepted");Reject(()=>bad.CreateObject(Slide(bad,Two),Text()));Require(!bad.IsDirty,"Bad target partly changed");
    var stale=Slide(p,Two);p.CreateObject(stale,Text());p.CreateObject(stale,Text());Require(Slide(p,Two).Objects.Count==2,"Stale target models do not resolve by identity");
});
Check("UTF16 target BOM and unknown source XML are retained byte for byte",()=>
{
    var enc=new UnicodeEncoding(false,true);var second=Second.Replace("encoding='utf-8'","encoding='utf-16'");var bytes=enc.GetPreamble().Concat(enc.GetBytes(second)).ToArray();
    var p=Open(extras:new(){{Two,bytes}});var added=p.CreateObject(Slide(p,Two),Text("Unicode: \u03bb \U0001f642"));var data=p.GetPackagePartBytes(Two);
    Require(data.AsSpan().StartsWith(new byte[]{255,254}) && enc.GetString(data,2,data.Length-2).Contains("<unknown keep = 'unchanged'/>"),"Target encoding/unknown XML normalized");
    Require(Item(StoryProject.Open(Save(p)),added.Id).Text==added.Text,"UTF16 new object failed reopen");p.Undo();Exact(p);
});
Check("A failing outer transaction restores creations and the previous saved state",()=>
{
    var p=Open();Reject(()=>p.RunTransaction(()=>{p.CreateObject(Slide(p,Two),Text());throw new InvalidOperationException("Fail");}));Require(!p.CanUndo && p.PendingChanges==0,"Creation rollback failed");
    var added=p.CreateObject(Slide(p,Two),Text());p.SaveCopy(Path.Combine(temporary,"saved-state.story"));Require(!p.IsDirty,"Saved creation remains dirty");p.Undo();Require(p.IsDirty,"Undo past saved creation not dirty");p.Redo();Require(!p.IsDirty && Item(p,added.Id).Text==added.Text,"Redo failed saved state");
});

if(!args.Contains("--fixtures-only"))
{
    using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot,"docs/corpus-v05-check-results.json"),Encoding.UTF8));
    foreach(var c in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c=>c.GetProperty("Status").GetString()=="passed"))
    {
        var source=CorpusPaths.Resolve(c.GetProperty("File").GetString()!);Check("Creation corpus: "+Path.GetFileName(source),()=>
        {
            var hash=Hash(source);var p=StoryProject.Open(source);var slide=p.Slides.FirstOrDefault(s=>p.CanCreateObject(s)) ?? throw new NotSupportedException("No mapped target");
            var created=p.CreateObject(slide,Text("New text \u03bb") with{X=20,Y=20});var shape=p.CreateObject(slide,Text("") with{Type=StoryNewObjectType.Oval,IsDecorative=true,X=100,Y=150,Width=80,Height=80});
            var saved=StoryProject.Open(Save(p));Require(Item(saved,created.Id).Text=="New text \u03bb" && Item(saved,shape.Id).Kind=="oval","Corpus creations failed independent reopen");
            p.Undo();p.Undo();Require(!p.CanUndo && p.PendingChanges==0,"Corpus creation history failed");Exact(p);Require(Hash(source)==hash,"Original corpus changed");corpus.Add(new{file=Path.GetFileName(source),created=2});
        });
    }
}
var report=new{timestamp_utc=DateTimeOffset.UtcNow,core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=cases.Count-failures,failed=failures,cases,corpus,limitations="New independent text/rectangle/rounded-rectangle/oval declarations. Source-backed checks do not certify native Storyline or accessibility runtime output."};
CorpusPaths.WriteAllText(Path.Combine(projectRoot,"docs/object-creation-v012-check-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),Encoding.UTF8);
Console.WriteLine(JsonSerializer.Serialize(new{report.passed,report.failed,errors=cases.Where(c=>(bool)c.GetType().GetProperty("passed")!.GetValue(c)! == false)}));
if(failures==0){if(!Path.GetFullPath(temporary).StartsWith(allowed+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Unsafe cleanup");Directory.Delete(temporary,true);}return failures==0?0:1;

