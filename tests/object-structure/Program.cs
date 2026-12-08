using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var projectRoot=Path.GetFullPath(args.Length>0?args[0]:Environment.CurrentDirectory);
var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"StoryCanvasObjectStructureChecks"));var temporary=Path.Combine(allowed,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temporary);
var cases=new List<object>();var corpus=new List<object>();var failures=0;var serial=0;
const string Part="story/slides/one.xml",A="11111111-1111-4111-8111-111111111111",B="22222222-2222-4222-8222-222222222222",LayerId="33333333-3333-4333-8333-333333333333";
const string ShapeA="<textBox g='11111111-1111-4111-8111-111111111111' verG='44444444-4444-4444-8444-444444444444' name='Alpha' zOrder='1' state='2147483655'><tmProps g='55555555-5555-4555-8555-555555555555' verG='66666666-6666-4666-8666-666666666666' cur='0' min='5000' visible='true'/><tmCtxLst><txtTmCtx g='77777777-7777-4777-8777-777777777777' verG='88888888-8888-4888-8888-888888888888' start='250' dur='4000'/></tmCtxLst><childLst/><trigLst/><stateLst/><loc l='10' t='20' r='110' b='60'/><text>Alpha text</text><plain>Alpha text</plain><opaque attr = 'retain'><![CDATA[opaque <data>]]></opaque></textBox>";
const string ShapeB="<rect g='22222222-2222-4222-8222-222222222222' verG='99999999-9999-4999-8999-999999999999' name='Beta' zOrder='3'><loc l='250' t='80' r='150' b='130'/><text>Beta text</text><plain>Beta text</plain><bG><solidFill><clr><srgbClr val='445566'/></clr></solidFill></bG></rect>";
const string Slide="<?xml version='1.0' encoding='utf-8'?>\r\n<!-- unknown prefix -->\r\n<sld g='slide-one' name='One'><shapeLst>\r\n"+ShapeA+"\r\n"+ShapeB+"\r\n</shapeLst><opaque value = 'exact'/></sld>";
byte[] Bytes(string value)=>Encoding.UTF8.GetBytes(value);
void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
void Check(string name,Action action){try{action();cases.Add(new{name,passed=true});}catch(Exception e){failures++;cases.Add(new{name,passed=false,detail=e.ToString()});}}
void Reject(Action action){try{action();}catch(Exception e)when(e is ArgumentException or InvalidOperationException or InvalidDataException or NotSupportedException){return;}throw new Exception("Expected rejection");}
string Hash(string path){using var s=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(s));}
StoryProject Open(string slide=Slide,Dictionary<string,byte[]>? extras=null)
{
    var path=Path.Combine(temporary,"source-"+(++serial)+".story");
    var parts=new Dictionary<string,byte[]>{{"story/story.xml",Bytes("<story><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></sceneLst></story>")},{"story/_rels/story.xml.rels",Bytes("<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Target='slides/one.xml' Type='urn:test:slide'/></Relationships>")},{Part,Bytes(slide)},{"unknown.bin",[0,255,1,254]},{"story/media/shared.bin",[7,8,9]}};
    if(extras!=null)foreach(var e in extras)parts[e.Key]=e.Value;
    using(var z=ZipFile.Open(path,ZipArchiveMode.Create))foreach(var e in parts){var entry=z.CreateEntry(e.Key,CompressionLevel.NoCompression);using var s=entry.Open();s.Write(e.Value);}
    return StoryProject.Open(path);
}
StoryObject Item(StoryProject p,string id)=>p.Slides[0].Objects.Single(o=>o.Id==id);
string Xml(StoryProject p,string part=Part)=>Encoding.UTF8.GetString(p.GetPackagePartBytes(part));
XElement Node(StoryProject p,string id,string part=Part)=>XDocument.Parse(Xml(p,part)).Descendants().Single(e=>e.Attribute("g")?.Value==id);
string Save(StoryProject p){var path=Path.Combine(temporary,"saved-"+(++serial)+".story");p.SaveCopy(path);return path;}
void ExactOriginal(StoryProject p)=>Require(Hash(Save(p))==Hash(p.FilePath),"All Undo did not restore original archive bytes");

Check("Duplicate regenerates object/timeline identities, flags and stacking without rewriting unknown source",()=>
{
    var p=Open();var hash=Hash(p.FilePath);var a=Item(p,A);var b=Item(p,B);var copied=p.DuplicateObjects([b,a]);
    Require(copied.Count==2 && copied[0].Name=="Alpha copy" && copied[1].Name=="Beta copy" && copied.All(o=>Guid.TryParse(o.Id,out _)),"Duplicate identity/order/name wrong");
    Require(copied[0].X==30 && copied[0].Y==40 && copied[0].StartMs==a.StartMs && copied[0].DurationMs==a.DurationMs && copied[1].X==b.X+20 && copied[1].FlipX,"Duplicate geometry/timing/flip differs");
    var raw=Xml(p);Require(raw.Contains(ShapeA) && raw.Contains(ShapeB) && raw.Count(c=>c=='\r')==Slide.Count(c=>c=='\r'),"Existing source or line endings rewritten");
    var clone=Node(p,copied[0].Id);var old=Node(p,A);Require(clone.Element("opaque")!.ToString(SaveOptions.DisableFormatting)==old.Element("opaque")!.ToString(SaveOptions.DisableFormatting),"Unknown clone data changed");
    Require((uint)clone.Attribute("state")! == (2147483655u|512u) && (string)old.Attribute("state")! =="2147483655","Explicit position flag or unknown bits wrong");
    var oldIds=old.DescendantsAndSelf().Attributes().Where(x=>x.Name.LocalName is "g" or "verG").Select(x=>x.Value).ToHashSet();
    var newIds=clone.DescendantsAndSelf().Attributes().Where(x=>x.Name.LocalName is "g" or "verG").Select(x=>x.Value).ToArray();
    Require(newIds.Length==oldIds.Count && newIds.Distinct().Count()==newIds.Length && newIds.All(id=>!oldIds.Contains(id)),"Nested timing IDs were shared with original");
    var reopened=StoryProject.Open(Save(p));Require(reopened.Slides[0].Objects.Count==4 && Hash(p.FilePath)==hash && reopened.Media.Count==p.Media.Count,"Duplicate save/reopen or original protection failed");
    p.Undo();Require(!p.CanUndo && p.PendingChanges==0,"Duplicate required multiple Undo steps");ExactOriginal(p);p.Redo();Require(Item(p,copied[0].Id).X==30,"Redo regenerated IDs or lost geometry");
});
Check("Duplicate edit and delete preserve separate reversible source ownership",()=>
{
    var p=Open();var clone=p.DuplicateObjects([Item(p,A)]).Single();p.UpdateText(clone,"Edited clone");
    Require(Item(p,A).Text=="Alpha text" && Item(p,clone.Id).Text=="Edited clone","Clone text edited original");p.DeleteObjects([clone]);
    Require(p.Slides[0].Objects.Count==2 && p.PendingChanges==0,"Deleting a new clone did not normalize exact source");ExactOriginal(p);
    p.Undo();Require(Item(p,clone.Id).Text=="Edited clone","Delete Undo lost clone text");p.Undo();Require(Item(p,clone.Id).Text=="Alpha text","Text Undo lost clone");p.Undo();ExactOriginal(p);
});
Check("Batch deletion removes only exact declarations and one Undo restores them",()=>
{
    var p=Open();p.DeleteObjects([Item(p,B),Item(p,A)]);
    Require(Xml(p)==Slide.Replace(ShapeA,"").Replace(ShapeB,"") && p.Slides[0].Objects.Count==0 && p.GetMediaBytes("story/media/shared.bin")!.SequenceEqual(new byte[]{7,8,9}),"Deletion rewrote unknown source or removed resources");
    var reopened=StoryProject.Open(Save(p));Require(reopened.Slides[0].Objects.Count==0,"Deletion did not reopen");p.Undo();Require(!p.CanUndo && p.Slides[0].Objects.Count==2,"Deletion Undo not atomic");ExactOriginal(p);
});
Check("External XML and encoded references block deletion without losing drafts or Redo",()=>
{
    foreach(var id in new[]{A,"55555555-5555-4555-8555-555555555555","44444444-4444-4444-8444-444444444444"})
    {
        var p=Open(extras:new Dictionary<string,byte[]>{{"unknown/refs.xml",Bytes("<refs><ref target='"+id.ToUpperInvariant()+"'/><encoded>&lt;ref g=&quot;"+id+"&quot;/&gt;</encoded></refs>")}});
        p.UpdateText(Item(p,B),"Keep draft");p.UpdateText(Item(p,B),"Redo draft");p.Undo();var changes=p.PendingChanges;
        Reject(()=>p.DeleteObjects([Item(p,A)]));Require(p.CanRedo && p.PendingChanges==changes && Item(p,B).Text=="Keep draft" && p.Slides[0].Objects.Count==2,"Reference rejection mutated project/history");p.Redo();Require(Item(p,B).Text=="Redo draft","Rejected deletion destroyed Redo");
    }
});
Check("Batch duplication remaps owned cross-references and inherited namespace aliases lexically",()=>
{
    var slide=Slide.Replace("<sld ","<sld xmlns='urn:test:shape' xmlns:q='urn:test:shape' xmlns:a='urn:test:ref' xmlns:b='urn:test:ref' ").Replace("<textBox ","<q:textBox ").Replace("</textBox>","</q:textBox>").Replace("<opaque attr = 'retain'>","<opaque attr = 'retain' b:owner='"+A+"'>").Replace("<rect ","<rect a:peer='"+A+"' ");
    var p=Open(slide);var clones=p.DuplicateObjects([Item(p,A),Item(p,B)]);var first=Node(p,clones[0].Id);var second=Node(p,clones[1].Id);
    Require(first.Name.NamespaceName=="urn:test:shape" && first.Elements().Single(e=>e.Name.LocalName=="opaque").Attribute(XName.Get("owner","urn:test:ref"))!.Value==clones[0].Id && second.Attribute(XName.Get("peer","urn:test:ref"))!.Value==clones[0].Id,"Owned cross-reference or namespace mapping wrong");
    Require(Xml(p).Contains("b:owner='") && Xml(p).Contains("a:peer='") && Xml(p).Contains("<q:textBox"),"Source prefixes/quotes were normalized");p.DeleteObjects(clones);Require(p.PendingChanges==0,"Owned clone references blocked batch removal");ExactOriginal(p);
});
Check("Unsupported state, behavior, group and embedded ownership reject the whole selection",()=>
{
    foreach(var extra in new[]{"<stateLst><state name='Hover'/></stateLst>","<trigLst><trig g='trigger'><data action='jumpToSlide'/></trig></trigLst>","<unknown g='owned-extra'/>","<animEffect type='fade'/>","<hLink enabled='true' trigG='trigger'/>"})
    {
        var modified=Slide.Replace("<childLst/><trigLst/><stateLst/>","<childLst/>"+extra);
        var p=Open(modified);Require(!p.CanDuplicateObjects([Item(p,A),Item(p,B)]),"Unsupported selection exposed duplication");Reject(()=>p.DuplicateObjects([Item(p,B),Item(p,A)]));Require(p.PendingChanges==0 && !p.CanUndo && p.Slides[0].Objects.Count==2,"Unsupported selection partly changed");
    }
    var q=Open();var foreign=StoryProject.Open(q.FilePath);Reject(()=>q.DuplicateObjects([Item(foreign,A)]));Reject(()=>q.DeleteObjects([Item(q,A),Item(q,A)]));Require(!q.CanUndo,"Foreign/duplicate selection left history");
});
Check("Offset and stacking validation reject before any duplicate can be inserted",()=>
{
    var p=Open();Reject(()=>p.DuplicateObjects([Item(p,A)],double.NaN,0));Reject(()=>p.DuplicateObjects([Item(p,A),Item(p,B)],99950,0));Require(!p.CanUndo && p.PendingChanges==0,"Invalid offset partly duplicated");
    var q=Open(Slide.Replace("zOrder='3'","zOrder='100000000'"));Reject(()=>q.DuplicateObjects([Item(q,A)]));Require(!q.CanUndo,"Unsupported stacking partly duplicated");
});
Check("Zero GUID sentinels and zero-offset source flags remain sentinels",()=>
{
    const string zero="00000000-0000-0000-0000-000000000000";
    var modified=Slide.Replace("44444444-4444-4444-8444-444444444444",zero).Replace("<childLst/>","<hLink enabled='false' trigG='"+zero+"'/><childLst/>");
    var p=Open(modified);var clone=p.DuplicateObjects([Item(p,A)],0,0).Single();var n=Node(p,clone.Id);
    Require((string)n.Attribute("verG")! ==zero && (string)n.Element("hLink")!.Attribute("trigG")! ==zero && (string)n.Attribute("state")! =="2147483655","Sentinel or no-offset geometry flags changed");p.DeleteObjects([clone]);Require(p.PendingChanges==0,"Zero sentinel falsely blocked deletion");ExactOriginal(p);
});
Check("Layers duplicate and delete only their owned declarations",()=>
{
    var layerShape=ShapeB.Replace(B,"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");var modified=Slide.Replace("</sld>","<sldLayerLst><sldLayer g='"+LayerId+"' name='Layer'><shapeLst>"+layerShape+"</shapeLst></sldLayer></sldLayerLst></sld>");
    var p=Open(modified);var source=p.Slides[0].Layers[0].Objects.Single();Reject(()=>p.DuplicateObjects([Item(p,A),source]));
    var clone=p.DuplicateObjects([source]).Single();Require(clone.LayerId==LayerId && p.Slides[0].Objects.Count==2 && p.Slides[0].Layers[0].Objects.Count==2,"Layer duplicate crossed source scope");p.DeleteObjects([clone]);Require(p.PendingChanges==0,"Layer removal failed exact normalization");ExactOriginal(p);
});
Check("UTF-16 BOM and unknown payload stay preserved through source-backed object actions",()=>
{
    var enc=new UnicodeEncoding(false,true,true);var text=Slide.Replace("encoding='utf-8'","encoding='utf-16'");var p=Open(extras:new Dictionary<string,byte[]>{{Part,enc.GetPreamble().Concat(enc.GetBytes(text)).ToArray()}});
    var clone=p.DuplicateObjects([Item(p,A)]).Single();var current=p.GetPackagePartBytes(Part);Require(current.AsSpan().StartsWith(new byte[]{255,254}) && enc.GetString(current,2,current.Length-2).Contains("<opaque attr = 'retain'>"),"Object action normalized encoding/unknown XML");
    Require(StoryProject.Open(Save(p)).Slides[0].Objects.Any(o=>o.Id==clone.Id),"UTF-16 clone did not reopen");p.Undo();ExactOriginal(p);
});
Check("Resource aliases and encoded self-identities cannot be guessed during duplication",()=>
{
    var p=Open(Slide.Replace("name='Alpha'","assetG='"+A+"' name='Alpha'"));Reject(()=>p.DuplicateObjects([Item(p,A)]));Require(!p.CanUndo,"Ambiguous resource identity partly changed");
    var q=Open(Slide.Replace("opaque &lt;data&gt;","unused").Replace("opaque <data>","identity "+A));Reject(()=>q.DuplicateObjects([Item(q,A)]));Require(!q.CanUndo,"Encoded identity partly changed");
});
Check("Source locks and empty geometry flags preserve their explicit editing contract",()=>
{
    var p=Open(Slide.Replace("state='2147483655'","state='23'"));Require(!p.CanDuplicateObjects([Item(p,A)]) && !p.CanDeleteObjects([Item(p,A)]),"Source lock was ignored");Reject(()=>p.DeleteObjects([Item(p,A)]));Require(!p.CanUndo,"Locked removal partly applied");
    var q=Open(Slide.Replace("state='2147483655'","state=''"));var clone=q.DuplicateObjects([Item(q,A)]).Single();Require((string)Node(q,clone.Id).Attribute("state")! =="","Empty source flags were invented");q.Undo();ExactOriginal(q);
});
Check("Equal stored stacking values keep source order when the selection is reversed",()=>
{
    var p=Open(Slide.Replace("zOrder='3'","zOrder='1'"));var copies=p.DuplicateObjects([Item(p,B),Item(p,A)]);Require(copies.Select(o=>o.Name).SequenceEqual(new[]{"Alpha copy","Beta copy"}),"Tied stacking values changed copied source order");p.Undo();ExactOriginal(p);
});
if(!args.Contains("--fixtures-only"))
{
    using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot,"docs/corpus-v05-check-results.json"),Encoding.UTF8));
    foreach(var c in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c=>c.GetProperty("Status").GetString()=="passed"))
    {
        var source=CorpusPaths.Resolve(c.GetProperty("File").GetString()!);
        Check("Object structure corpus: "+Path.GetFileName(source),()=>
        {
            var hash=Hash(source);var p=StoryProject.Open(source);var scopes=p.Slides.SelectMany(s=>new[]{(Slide:s,Layer:"",Objects:s.Objects)}.Concat(s.Layers.Select(l=>(Slide:s,Layer:l.Id,Objects:l.Objects))));var sampled=0;var supported=0;
            foreach(var scope in scopes)
            {
                var eligible=scope.Objects.Where(o=>p.CanDuplicateObjects([o])).ToArray();supported+=eligible.Length;
                if(sampled>=2 || eligible.Length==0)continue;
                var item=eligible[0];var original=p.GetPackagePartBytes(scope.Slide.PartName);var count=scope.Objects.Count;var media=p.Media.Count;var clone=p.DuplicateObjects([item]).Single();
                Require(Math.Abs(clone.X-item.X-20)<.000001 && Math.Abs(clone.Y-item.Y-20)<.000001 && clone.Kind==item.Kind && clone.Text==item.Text && p.Media.Count==media,"Corpus clone appearance/resource changed");
                var output=Save(p);var reopened=StoryProject.Open(output);var s=reopened.Slides.Single(s=>s.PartName==scope.Slide.PartName);var objects=scope.Layer.Length==0?s.Objects:s.Layers.Single(l=>l.Id==scope.Layer).Objects;
                Require(objects.Count==count+1 && objects.Single(o=>o.Id==clone.Id).Text==item.Text,"Corpus clone failed reopen");p.DeleteObjects([clone]);
                Require(p.GetPackagePartBytes(scope.Slide.PartName).AsSpan().SequenceEqual(original) && p.PendingChanges==0,"Deleting corpus clone changed original part");ExactOriginal(p);
                while(p.CanUndo)p.Undo();Require(p.PendingChanges==0,"Corpus history did not restore original");sampled++;
            }
            Require(Hash(source)==hash,"Original corpus project changed");corpus.Add(new{file=Path.GetFileName(source),supported,sampled});
        });
    }
}
var report=new{timestamp_utc=DateTimeOffset.UtcNow,core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=cases.Count-failures,failed=failures,cases,corpus,
    limitations="Independent mapped source text/shape/picture declarations only. Stateful, grouped, inherited, linked, animated and unmapped embedded ownership stay read-only. XML references are checked before deletion; opaque non-XML embedded reference semantics/native acceptance are not certified. Clipboard is covered separately by object-clipboard; new object factories and grouping remain unfinished."};
CorpusPaths.WriteAllText(Path.Combine(projectRoot,"docs/object-structure-v012-check-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),Encoding.UTF8);Console.WriteLine(JsonSerializer.Serialize(new{report.passed,report.failed,errors=cases.Where(c=>(bool)c.GetType().GetProperty("passed")!.GetValue(c)! == false),corpus}));
if(failures==0){if(!Path.GetFullPath(temporary).StartsWith(allowed+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Unsafe cleanup target");Directory.Delete(temporary,true);}
return failures==0?0:1;
