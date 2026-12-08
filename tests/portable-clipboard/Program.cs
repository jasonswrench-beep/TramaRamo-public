using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using TramaRamo.Core;

var root=Path.GetFullPath(args.Length>0?args[0]:Environment.CurrentDirectory);
var temporary=Path.Combine(Path.GetTempPath(),"StoryCanvasPortableClipboard-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temporary);
var cases=new List<object>();var failures=0;var serial=0;
const string Part="story/slides/slide.xml",Layer="layer";
void Require(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
void Reject(Action action){try{action();}catch(Exception e)when(e is NotSupportedException or ArgumentException or InvalidDataException or InvalidOperationException or System.Xml.XmlException or JsonException or OverflowException){return;}throw new Exception("Expected portable contract rejection");}
void Check(string name,Action action){try{action();cases.Add(new{name,passed=true});}catch(Exception e){failures++;cases.Add(new{name,passed=false,detail=e.ToString()});}}
string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
StoryProject Open(string ns="",bool utf16=false)
{
    var path=Path.Combine(temporary,"source-"+(++serial)+".story");
    using(var zip=ZipFile.Open(path,ZipArchiveMode.Create))
    {
        void Add(string name,byte[] bytes){using var stream=zip.CreateEntry(name).Open();stream.Write(bytes);}
        Add("story/story.xml",Encoding.UTF8.GetBytes("<story><propLst><sz w='960' h='540'/></propLst><sceneLst/></story>"));
        var encoding=utf16?new UnicodeEncoding(false,true,true):(Encoding)new UTF8Encoding(false);
        var xml="<?xml version='1.0' encoding='"+(utf16?"utf-16":"utf-8")+"'?><sld xmlns='"+ns+"' g='slide' name='Slide'><shapeLst/><sldLayerLst><sldLayer g='layer' name='Layer'><shapeLst/></sldLayer></sldLayerLst><unknown keep = 'exact'/></sld>";
        Add(Part,encoding.GetPreamble().Concat(encoding.GetBytes(xml)).ToArray());Add("unknown.bin",[0,255,42]);
    }
    return StoryProject.Open(path);
}
StorySlide Slide(StoryProject p)=>p.Slides.Single();
StoryObject Add(StoryProject p,StoryNewObjectType type=StoryNewObjectType.TextBox,string name="Label",string text="Portable & <text>\nsecond line")=>p.CreateObject(Slide(p),new(){Type=type,Name=name,Text=text,X=15,Y=25,Width=280,Height=120});
string Save(StoryProject p){var path=Path.Combine(temporary,"saved-"+(++serial)+".story");p.SaveCopy(path);return path;}
XDocument Xml(StoryProject p)=>LexicalRead(p.GetPackagePartBytes(Part));
XDocument LexicalRead(byte[] bytes){using var stream=new MemoryStream(bytes);return XDocument.Load(stream);}
StoryObjectClipboard Transfer(StoryProject source,StoryProject target,params StoryObject[] items)=>target.ReadObjectClipboard(source.CopyObjects(items).ToJson());
string Change(string json,Action<XElement> mutate){var envelope=JsonNode.Parse(json)!.AsObject();var doc=XDocument.Parse(envelope["xml"]!.GetValue<string>());mutate(doc.Root!.Elements().Single());envelope["xml"]=doc.ToString(SaveOptions.DisableFormatting);return envelope.ToJsonString();}
Check("Four dependency-free factories cross sessions, preserve explicit content and save/reopen",()=>{
    foreach(var type in Enum.GetValues<StoryNewObjectType>())
    {
        var source=Open("urn:source");var sourceHash=Hash(source.FilePath);var item=Add(source,type);var snapshot=source.GetPackagePartBytes(Part);var target=Open("urn:target");var before=Hash(target.FilePath);var count=target.EntryCount;
        var data=Transfer(source,target,item);Require(target.CanPasteObjects(data,Slide(target)),"Mapped foreign factory rejected");var added=target.PasteObjects(data,Slide(target)).Single();
        Require(added.Kind==item.Kind && added.Text==item.Text && added.X==35 && added.Y==45 && added.Id!=item.Id,"Portable content/position/identity changed");
        Require(added.TextRuns.All(r=>r.FontFamily=="Arial" && r.FontSize==24) && target.EntryCount==count,"Explicit fonts or package catalog changed");
        var node=Xml(target).Descendants().Single(n=>n.Attribute("g")?.Value==added.Id);Require(node.DescendantsAndSelf().All(n=>n.Name.NamespaceName=="urn:target"),"Source namespace was transplanted into target");
        Require(source.GetPackagePartBytes(Part).SequenceEqual(snapshot) && Hash(source.FilePath)==sourceHash,"Source snapshot changed");
        var reopened=StoryProject.Open(Save(target));Require(Slide(reopened).Objects.Single().Text==item.Text,"Portable save/reopen failed");
        target.Undo();Require(!target.CanUndo && Hash(Save(target))==before,"Foreign paste was not one exact Undo");target.Redo();Require(Slide(target).Objects.Single().Id==added.Id,"Redo changed owned identity");
    }
});
Check("Mixed portable batches remap six owned GUIDs, numeric IDs and case-insensitive names",()=>{
    var source=Open();var a=Add(source,name:"Same");var b=Add(source,StoryNewObjectType.Oval,"same");var target=Open();Add(target,name:"Same copy");var original=Xml(target);
    var added=target.PasteObjects(Transfer(source,target,b,a),Slide(target));Require(added.Count==2 && added[0].Kind=="textBox" && added[1].Kind=="oval","Source stack order changed");
    var nodes=Xml(target).Descendants().Where(n=>added.Any(o=>o.Id==n.Attribute("g")?.Value)).ToArray();
    var ids=nodes.SelectMany(n=>n.DescendantsAndSelf().Attributes()).Where(a=>a.Name.LocalName is "g" or "verG").Select(a=>a.Value).ToArray();
    Require(ids.Length==12 && ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()==12,"Owned identities overlap");
    var all=Slide(target).Objects;Require(all.Select(o=>o.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()==3,"Portable names collided");
    Require(nodes.Select(n=>n.Attribute("id")!.Value).Order().SequenceEqual(new[]{"2","3"}),"Local numeric IDs collided");target.Undo();Require(XNode.DeepEquals(Xml(target),original),"Batch Undo lost existing object");
});
Check("A captured snapshot pastes after source file removal or reopening",()=>{
    var source=Open();var item=Add(source);var json=source.CopyObjects([item]).ToJson();var unchanged=Hash(source.FilePath);var reopened=StoryProject.Open(source.FilePath);Require(!reopened.CanUndo,"New session had source history");
    File.Delete(source.FilePath);var target=Open();var added=target.PasteObjects(target.ReadObjectClipboard(json),Slide(target)).Single();Require(added.Text==item.Text && unchanged.Length==64,"Paste fetched source file rather than immutable payload");
});
Check("Destination layer and UTF-16 source encoding survive portable insertion",()=>{
    var source=Open();var item=Add(source);var target=Open("urn:target",true);var added=target.PasteObjects(Transfer(source,target,item),Slide(target),Layer,0,0).Single();
    var bytes=target.GetPackagePartBytes(Part);Require(bytes.AsSpan().StartsWith(new byte[]{255,254}) && new UnicodeEncoding(false,true,true).GetString(bytes,2,bytes.Length-2).Contains("keep = 'exact'"),"Portable insertion rewrote encoding/unknown XML");
    Require(added.LayerId==Layer && Slide(target).Objects.Count==0 && Slide(target).Layers.Single().Objects.Single().Id==added.Id,"Portable layer ownership failed");
});
Check("Unknown/global/embedded dependencies cannot be silently dropped by portable conversion",()=>{
    var source=Open();var item=Add(source);var raw=source.CopyObjects([item]).ToJson();
    var mutations=new Action<XElement>[] {
        n=>n.SetAttributeValue("styleG",Guid.NewGuid().ToString()),n=>n.SetAttributeValue("fontG",Guid.NewGuid().ToString()),
        n=>n.Add(new XElement(n.Name.Namespace+"unknown",new XAttribute("keep","source"))),n=>n.SetAttributeValue("layoutG",Guid.NewGuid().ToString()),
        n=>n.SetAttributeValue("external","https://example.invalid"),n=>n.Elements().Single(e=>e.Name.LocalName=="text").Value="<!DOCTYPE Document [<!ENTITY x 'blocked'>]><Document>&x;</Document>",
        n=>n.Elements().Single(e=>e.Name.LocalName=="fmtText").Value="<Document><Embedded relation='r1'/></Document>"
    };
    foreach(var mutation in mutations){var target=Open();var data=target.ReadObjectClipboard(Change(raw,mutation));Require(!target.CanPasteObjects(data,Slide(target)),"Unknown dependency exposed portable paste");Reject(()=>target.PasteObjects(data,Slide(target)));Require(!target.CanUndo && !target.IsDirty,"Rejected dependency partly applied");}
});
Check("Theme/URI/custom font data and altered appearance reject instead of using target defaults",()=>{
    var source=Open();var item=Add(source);var raw=source.CopyObjects([item]).ToJson();
    foreach(var font in new[]{"+mj-lt","asset:font-guid","https://example.invalid/font","Unmapped Custom Font"}){
        var json=Change(raw,n=>{foreach(var text in n.Elements().Where(e=>e.Name.LocalName is "text" or "fmtText")){var rich=XDocument.Parse(text.Value);foreach(var style in rich.Descendants("Style").Where(e=>e.Attribute("FontFamily")!=null))style.SetAttributeValue("FontFamily",font);text.Value=rich.ToString(SaveOptions.DisableFormatting);}n.Elements().Single(e=>e.Name.LocalName=="resize").SetAttributeValue("fontNm",font);});
        var target=Open();var data=target.ReadObjectClipboard(json);Require(!target.CanPasteObjects(data,Slide(target)),"Unmapped font ownership accepted");Reject(()=>target.PasteObjects(data,Slide(target)));
    }
    var q=Open();var altered=q.ReadObjectClipboard(Change(raw,n=>n.SetAttributeValue("acc","inherit")));Require(!q.CanPasteObjects(altered,Slide(q)),"Inherited accessibility accepted");
});
Check("Foreign cut retains source independence and cannot create a partial target batch",()=>{
    var source=Open();var item=Add(source);var data=source.CopyObjects([item],true);source.DeleteObjects([item]);var target=Open();var added=target.PasteObjects(target.ReadObjectClipboard(data.ToJson()),Slide(target),"",0,0).Single();
    Require(added.Name=="Label" && added.X==15,"Cut paste changed requested name/position");target.Undo();Require(Slide(source).Objects.Count==0,"Target Undo restored another project's cut");source.Undo();Require(Slide(source).Objects.Single().Id==item.Id,"Source Cut Undo failed");
    var a=Add(source,name:"Second");var raw=source.CopyObjects(Slide(source).Objects).ToJson();var doc=JsonNode.Parse(raw)!.AsObject();var nodes=XDocument.Parse(doc["xml"]!.GetValue<string>());nodes.Root!.Elements().Last().SetAttributeValue("styleG","unmapped");doc["xml"]=nodes.ToString(SaveOptions.DisableFormatting);
    var invalid=target.ReadObjectClipboard(doc.ToJsonString());Reject(()=>target.PasteObjects(invalid,Slide(target)));Require(!target.CanUndo && target.CanRedo && Slide(target).Objects.Count==0,"Invalid second object lost source/Redo");
});
Check("Invalid geometry, foreign targets and outer rollback retain target Redo",()=>{
    var source=Open();var item=Add(source);var target=Open();var data=Transfer(source,target,item);Add(target);target.Undo();var before=target.GetPackagePartBytes(Part);
    Reject(()=>target.PasteObjects(data,Slide(target),"",double.PositiveInfinity,0));Reject(()=>target.PasteObjects(data,Slide(target),"",100000,0));Reject(()=>target.PasteObjects(data,Slide(source)));
    try{target.RunTransaction(()=>{target.PasteObjects(data,Slide(target));throw new InvalidOperationException("rollback");});}catch(InvalidOperationException){}
    Require(target.CanRedo && !target.CanUndo && before.SequenceEqual(target.GetPackagePartBytes(Part)),"Failed portable paste lost Redo/source");
});
Check("Decorative empty shapes retain accessibility choice without importing course parts",()=>{
    var source=Open();var item=source.CreateObject(Slide(source),new(){Type=StoryNewObjectType.Rectangle,Text="",IsDecorative=true});var target=Open();
    var added=target.PasteObjects(Transfer(source,target,item),Slide(target)).Single();var node=Xml(target).Descendants().Single(n=>n.Attribute("g")?.Value==added.Id);
    Require(added.Text=="" && node.Attribute("acc")?.Value=="false","Portable conversion changed decorative ownership");
});
Check("Payload remains bounded and stale/forged resource bindings cannot turn into portable content",()=>{
    var source=Open();var item=Add(source);var target=Open();Reject(()=>target.ReadObjectClipboard(new string('x',8*1024*1024+1)));
    var json=Change(source.CopyObjects([item]).ToJson(),n=>n.SetAttributeValue("assetG",Guid.NewGuid().ToString()));var data=target.ReadObjectClipboard(json);Require(!target.CanPasteObjects(data,Slide(target)),"Foreign asset reference accepted");Reject(()=>target.PasteObjects(data,Slide(target)));Require(!target.IsDirty,"Forged dependency mutated target");
});
Check("Actual styled runs retain fonts, decorations, alpha colors and source snapshots across projects",()=>{
    var source=Open();var item=Add(source,text:"Heading\nBody");
    source.UpdateTextStyle(item,0,new(FontFamily:"Georgia",FontSize:32,Bold:true,Italic:true,Underline:true,Color:"#80123456"));
    source.UpdateTextStyle(item,1,new(FontFamily:"Verdana",FontSize:18,Strikeout:true,Color:"#ABCDEF"));
    var original=source.GetPackagePartBytes(Part);var target=Open("urn:target",true);var before=Hash(target.FilePath);var data=Transfer(source,target,Slide(source).Objects.Single());
    Require(target.CanPasteObjects(data,Slide(target)),"Edited explicit rich text was not portable");var added=target.PasteObjects(data,Slide(target)).Single();
    var first=added.TextRuns[0];var second=added.TextRuns[1];
    Require(first.Text=="Heading" && first.FontFamily=="Georgia" && first.FontSize==32 && first.Bold && first.Italic && first.Underline && !first.Strikeout && first.Color=="#80123456","First run formatting changed");
    Require(second.Text=="Body" && second.FontFamily=="Verdana" && second.FontSize==18 && !second.Bold && second.Strikeout && second.Color=="#ABCDEF","Second run formatting changed");
    Require(source.GetPackagePartBytes(Part).SequenceEqual(original),"Portable formatting edited the source snapshot");
    var saved=StoryProject.Open(Save(target));Require(Slide(saved).Objects.Single().TextRuns[0].Underline && Slide(saved).Objects.Single().TextRuns[1].Strikeout,"Rich formatting failed save/reopen");
    target.Undo();Require(!target.CanUndo && Hash(Save(target))==before,"Rich paste was not one exact Undo");target.Redo();Require(Slide(target).Objects.Single().Id==added.Id,"Rich paste Redo changed identity");
});
Check("Whole-object editing can produce portable mixed-style spans without flattening them",()=>{
    var source=Open();var item=Add(source,text:"AB\nCD");source.UpdateTextStyle(item,0,new(Bold:true));source.UpdateTextStyle(item,1,new(Italic:true));source.UpdateText(item,"ABCD");
    var target=Open();var added=target.PasteObjects(Transfer(source,target,Slide(source).Objects.Single()),Slide(target)).Single();
    Require(added.Text=="ABCD" && added.TextRuns.Count==2 && added.TextRuns[0].Text=="AB" && added.TextRuns[0].Bold && added.TextRuns[1].Text=="CD" && added.TextRuns[1].Italic,"Portable rich text flattened edited run boundaries");
    target.UpdateTextStyle(added,1,new(Underline:true));Require(Slide(target).Objects.Single().TextRuns[1].Underline && !Slide(source).Objects.Single().TextRuns[1].Underline,"Pasted run editing changed the donor");
});
Check("Unicode, empty paragraphs, CRLF plain mirrors and explicit alignment remain portable",()=>{
    var source=Open();var item=Add(source,text:"é 😀\n\nLast");var raw=source.CopyObjects([item]).ToJson();
    var json=Change(raw,n=>{
        foreach(var part in n.Elements().Where(e=>e.Name.LocalName is "text" or "fmtText")){
            var doc=XDocument.Parse(part.Value);foreach(var paragraph in doc.Descendants("Block").Elements("Style"))paragraph.SetAttributeValue("Justification","Right");part.Value=doc.ToString();
        }
        n.Elements().Single(e=>e.Name.LocalName=="plain").Value="é 😀\r\n\r\nLast";
    });
    var target=Open();var added=target.PasteObjects(target.ReadObjectClipboard(json),Slide(target)).Single();
    Require(added.Text.Replace("\r\n","\n")=="é 😀\n\nLast" && added.Paragraphs.Count==3 && added.Paragraphs.All(p=>p.Alignment=="Right"),"Portable paragraphs/content changed");
});
Check("Known optional defaults become explicit on the recipient without rewriting source",()=>{
    var source=Open();var item=Add(source);var before=source.GetPackagePartBytes(Part);var target=Open();var added=target.PasteObjects(Transfer(source,target,item),Slide(target)).Single();
    var node=Xml(target).Descendants().Single(e=>e.Attribute("g")?.Value==added.Id);var doc=XDocument.Parse(node.Elements().Single(e=>e.Name.LocalName=="text").Value);
    Require(doc.Descendants("Span").Elements("Style").All(e=>e.Attribute("FontIsUnderline")?.Value=="False" && e.Attribute("FontIsStrikeout")?.Value=="False" && e.Attribute("Elevation")?.Value=="Normal"),"Recipient still depends on omitted optional run defaults");
    Require(before.SequenceEqual(source.GetPackagePartBytes(Part)),"Default materialization edited source");
    var third=Open();Require(third.CanPasteObjects(Transfer(target,third,added),Slide(third)),"Materialized explicit defaults were not portable again");
});
Check("Every rich-text run rejects unknown dependencies and invalid styles, including later spans",()=>{
    var source=Open();var item=Add(source);var raw=source.CopyObjects([item]).ToJson();
    var mutations=new Action<XDocument>[] {
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("FontFamily","+mj-lt"),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("FontFamily","https://example.invalid/font"),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("FontSize","NaN"),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("FontSize","501"),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("ForegroundColor","accent1"),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("FontIsBold","inherit"),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("FontFamily",null),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("fontG",Guid.NewGuid().ToString()),
        d=>d.Descendants("Span").Last().Element("Style")!.SetAttributeValue("Elevation","Superscript"),
        d=>d.Root!.Add(new XComment("opaque")),
        d=>d.Descendants("Block").Last().Add(new XElement("Hyperlink",new XAttribute("Target","r1"))),
        d=>d.Descendants("Span").Last().SetAttributeValue(XName.Get("alias","urn:foreign"),"font")
    };
    foreach(var mutation in mutations){var json=Change(raw,n=>{foreach(var text in n.Elements().Where(e=>e.Name.LocalName is "text" or "fmtText")){var doc=XDocument.Parse(text.Value);mutation(doc);text.Value=doc.ToString(SaveOptions.DisableFormatting);}});var target=Open();var data=target.ReadObjectClipboard(json);Require(!target.CanPasteObjects(data,Slide(target)),"Unmapped rich dependency exposed Paste");Reject(()=>target.PasteObjects(data,Slide(target)));Require(!target.IsDirty && !target.CanUndo,"Invalid rich style partly applied");}
});
Check("Mismatched rich mirrors or plain text preserve target Redo and source bytes",()=>{
    var source=Open();var item=Add(source);var raw=source.CopyObjects([item]).ToJson();
    foreach(var json in new[]{Change(raw,n=>n.Elements().Single(e=>e.Name.LocalName=="plain").Value="Mismatch"),Change(raw,n=>{var text=n.Elements().Single(e=>e.Name.LocalName=="fmtText");var doc=XDocument.Parse(text.Value);doc.Descendants("Span").First().Element("Style")!.SetAttributeValue("FontIsBold","True");text.Value=doc.ToString(SaveOptions.DisableFormatting);})}){
        var target=Open();Add(target);target.Undo();var before=target.GetPackagePartBytes(Part);var data=target.ReadObjectClipboard(json);Reject(()=>target.PasteObjects(data,Slide(target)));Require(target.CanRedo && !target.CanUndo && before.SequenceEqual(target.GetPackagePartBytes(Part)),"Mirror mismatch lost Redo/source");
    }
});
Check("Aggregate embedded rich-text records have their own limit inside the payload byte cap",()=>{
    var source=Open();var item=Add(source,text:"x");var raw=source.CopyObjects([item]).ToJson();
    var json=Change(raw,n=>{
        foreach(var text in n.Elements().Where(e=>e.Name.LocalName is "text" or "fmtText")){
            var doc=XDocument.Parse(text.Value);var block=doc.Descendants("Block").Single();var template=new XElement(block.Element("Span")!);block.Elements("Span").Remove();for(var i=0;i<6300;i++)block.Add(new XElement(template));text.Value=doc.ToString(SaveOptions.DisableFormatting);
        }
        n.Elements().Single(e=>e.Name.LocalName=="plain").Value=new string('x',6300);
    });
    Require(Encoding.UTF8.GetByteCount(json)<8*1024*1024,"Embedded budget test accidentally exceeded envelope limit");var target=Open();var data=target.ReadObjectClipboard(json);Require(!target.CanPasteObjects(data,Slide(target)),"Aggregate embedded record limit was ignored");Reject(()=>target.PasteObjects(data,Slide(target)));Require(!target.CanUndo,"Oversized rich graph partly applied");
});
Check("Immutable formatted snapshots retain old styles after donor and recipient edits",()=>{
    var source=Open();var item=Add(source,text:"Captured style");source.UpdateTextStyle(item,-1,new(FontFamily:"Georgia",Bold:true));
    var target=Open();var data=Transfer(source,target,Slide(source).Objects.Single());Require(target.CanPasteObjects(data,Slide(target)),"Initial formatted snapshot proof failed");
    source.UpdateTextStyle(item,-1,new(FontFamily:"Verdana",Bold:false));source.UpdateText(item,"Later donor text");
    var first=target.PasteObjects(data,Slide(target)).Single();Require(first.Text=="Captured style" && first.TextRuns.All(r=>r.FontFamily=="Georgia" && r.Bold),"Snapshot followed later donor edits");
    target.UpdateTextStyle(first,-1,new(Italic:true));var second=target.PasteObjects(data,Slide(target)).Single();Require(second.TextRuns.All(r=>r.FontFamily=="Georgia" && r.Bold && !r.Italic),"Recipient edits changed immutable clipboard formatting");
    var fresh=Transfer(source,target,Slide(source).Objects.Single());var third=target.PasteObjects(fresh,Slide(target)).Single();Require(third.Text=="Later donor text" && third.TextRuns.All(r=>r.FontFamily=="Verdana" && !r.Bold),"A newly copied snapshot reused old formatting");
});
var report=new{timestamp_utc=DateTimeOffset.UtcNow,core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=cases.Count-failures,failed=failures,cases,limitations="Closed canonical factory objects only. No media/font registry import, native OS clipboard or native acceptance claim."};
Directory.CreateDirectory(Path.Combine(root,"check-results"));CorpusPaths.WriteAllText(Path.Combine(root,"check-results/portable-clipboard-pending-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),Encoding.UTF8);Console.WriteLine(JsonSerializer.Serialize(report));
if(failures==0)Directory.Delete(temporary,true);return failures==0?0:1;
