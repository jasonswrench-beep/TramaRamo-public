using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TramaRamo.Core;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var projectRoot=Path.GetFullPath(args.Length>0 ? args[0] : Environment.CurrentDirectory);
var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"StoryCanvasPartChecks"));
var root=Path.Combine(allowed,Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
var cases=new List<object>(); var failures=0;
var empty=new Dictionary<string,byte[]>();
void Require(bool value,string message) { if(!value) throw new InvalidDataException(message); }
void Check(string name,Action action) { try { action(); cases.Add(new{name,passed=true}); } catch(Exception e) { failures++; cases.Add(new{name,passed=false,detail=e.ToString()}); } }
void Reject(Action action) { try { action(); } catch(Exception e) when(e is ArgumentException or IOException or InvalidDataException or NotSupportedException) { return; } throw new InvalidDataException("Expected rejection"); }
string PathFor(string name)=>Path.Combine(root,name+".story");
byte[] Utf8(string s)=>Encoding.UTF8.GetBytes(s);
var fixtures=Enumerable.Range(0,5).Select(i=>new Part(i==4 ? "old/café.xml" : "old/remove.xml",Utf8("Unique removed payload "+i),i==1 ? (ushort)0 : (ushort)8,i is 2 or 3,i!=3,i!=4)).ToArray();

Check("Empty extended change plans preserve every original archive byte",()=>
{
    for(var i=0;i<fixtures.Length;i++)
    {
        var source=PathFor("no-change-"+i); File.WriteAllBytes(source,Build([fixtures[i],new Part("keep.bin",[1,2,3],8,false,true,true)]));
        var copy=PathFor("no-change-copy-"+i); PreservingZip.WriteCopy(source,copy,empty,empty,Array.Empty<string>());
        Require(Hash(source)==Hash(copy),"Empty part plan changed raw archive bytes");
    }
});
Check("Combined additions, replacement and removal preserve unknown records, gaps and metadata",()=>
{
    for(var i=0;i<fixtures.Length;i++)
    {
        var removed=fixtures[i]; var source=PathFor("plan-"+i);
        File.WriteAllBytes(source,Build([removed,new Part("keep.bin",Utf8("Original replacement"),8,true,true,true),new Part("opaque/untouched.bin",[0,255,2,128,3],0,false,true,true)]));
        var hash=Hash(source); var before=File.ReadAllBytes(source); var target=PathFor("plan-result-"+i);
        var added=new Dictionary<string,byte[]> { ["story/new/声.xml"]=Utf8("<new>Unicode Ω</new>"),["story/media/empty.bin"]=[] };
        var replacements=new Dictionary<string,byte[]> { ["keep.bin"]=Utf8("Replaced existing bytes") };
        PreservingZip.WriteCopy(source,target,replacements,added,new[]{removed.Name});
        var after=File.ReadAllBytes(target); var actual=Read(target);
        Require(actual.Count==4 && !actual.ContainsKey(removed.Name),"Added/removed count or identity wrong");
        Require(actual["keep.bin"].SequenceEqual(replacements["keep.bin"]) && added.All(p=>actual[p.Key].SequenceEqual(p.Value)),"Changed or added payload differs");
        Require(actual["opaque/untouched.bin"].SequenceEqual(new byte[]{0,255,2,128,3}),"Unknown payload changed");
        VerifySurvivors(before,after,new HashSet<string>{removed.Name},replacements.Keys.ToHashSet(),Require);
        var oldRecord=Records(before).Single(r=>r.Name==removed.Name);
        Require(after.AsSpan().IndexOf(before.AsSpan(oldRecord.DataStart,oldRecord.CompressedSize))<0,"Removed compressed payload remained as orphan data");
        Require(Records(after).Select(r=>r.Name).SequenceEqual(Records(before).Where(r=>r.Name!=removed.Name).Select(r=>r.Name).Concat(added.Keys.Order(StringComparer.Ordinal))),"Unchanged central order or deterministic addition order changed");
        foreach(var entry in Records(after).Where(r=>added.ContainsKey(r.Name)))
        {
            Require((U16(after,entry.CentralStart+8)&0x800)!=0 && U16(after,entry.CentralStart+10)==8,"New entry is not UTF-8/Deflate");
            Require(U32(after,entry.CentralStart+16)==Crc(added[entry.Name]),"New CRC does not match independent calculation");
        }
        for(var n=0;n<3;n++) Require(after.AsSpan().IndexOf(Encoding.ASCII.GetBytes("UNOWNED-GAP-"+n+"!"))>=0,"Removed part swallowed unclassified gap bytes");
        Require(Hash(source)==hash,"Part plan changed source archive");
    }
});
Check("Removing first, middle, last and all entries preserves unrelated bytes without orphan payload",()=>
{
    var parts=new[]{new Part("a.bin",Utf8("Only-A-payload"),0,false,true,true),new Part("b.bin",Utf8("Only-B-payload"),8,true,false,true),new Part("c.bin",Utf8("Only-C-payload"),0,false,true,true)};
    var source=PathFor("remove-positions"); File.WriteAllBytes(source,Build(parts)); var before=File.ReadAllBytes(source);
    foreach(var removed in new[]{new[]{"a.bin"},new[]{"b.bin"},new[]{"c.bin"},new[]{"a.bin","b.bin","c.bin"}})
    {
        var target=PathFor("remove-"+string.Join('-',removed)); PreservingZip.WriteCopy(source,target,empty,empty,removed);
        var after=File.ReadAllBytes(target); Require(Read(target).Keys.ToHashSet().SetEquals(parts.Select(p=>p.Name).Except(removed)),"Removal changed other identities");
        VerifySurvivors(before,after,removed.ToHashSet(),[],Require);
        foreach(var entry in Records(before).Where(r=>removed.Contains(r.Name))) Require(after.AsSpan().IndexOf(before.AsSpan(entry.DataStart,entry.CompressedSize))<0,"Removed payload retained");
        for(var n=0;n<3;n++) Require(after.AsSpan().IndexOf(Encoding.ASCII.GetBytes("UNOWNED-GAP-"+n+"!"))>=0,"Gap bytes were removed");
    }
});
Check("Directory removal is exact and never recursively removes contained files",()=>
{
    var source=PathFor("directory"); File.WriteAllBytes(source,Build([new Part("assets/",[],0,false,true,true),new Part("assets/keep.bin",[1,2,3],0,false,true,true)]));
    var target=PathFor("directory-removed"); PreservingZip.WriteCopy(source,target,empty,empty,new[]{"assets/"});
    Require(Read(target).Keys.SequenceEqual(new[]{"assets/keep.bin"}),"Exact directory removal deleted its contents");
});
Check("Empty archives accept deterministic added parts including Unicode and empty payloads",()=>
{
    var source=PathFor("empty"); File.WriteAllBytes(source,Build([]));
    var added=new Dictionary<string,byte[]> { ["z/空.xml"]=Utf8("<empty/>"),["a/empty.bin"]=[] };
    var first=PathFor("empty-first"); var second=PathFor("empty-second"); PreservingZip.WriteCopy(source,first,empty,added,Array.Empty<string>());
    PreservingZip.WriteCopy(source,second,empty,added.Reverse().ToDictionary(p=>p.Key,p=>p.Value),Array.Empty<string>());
    Require(Hash(first)==Hash(second) && Read(first).Keys.SequenceEqual(added.Keys.Order(StringComparer.Ordinal)),"New entry metadata/order is not deterministic");
});
Check("Invalid new names and conflicting plans retain existing source and destination bytes",()=>
{
    var source=PathFor("invalid-source"); File.WriteAllBytes(source,Build([new Part("keep.bin",[1,2,3],0,false,true,true)]));
    var target=PathFor("invalid-target"); File.WriteAllText(target,"Existing destination",Encoding.UTF8); var hash=Hash(target); var original=Hash(source);
    void Invalid(Dictionary<string,byte[]> replace,Dictionary<string,byte[]> add,string[] remove) { Reject(()=>PreservingZip.WriteCopy(source,target,replace,add,remove,true)); Require(Hash(target)==hash && Hash(source)==original,"Invalid plan changed existing data"); }
    foreach(var name in new[]{"","/absolute","../escape","story/../x","story/./x","story//x","story\\x","story/x/","C:bad","story/%2e%2e/x","story/%2f/x","story/%5c/x","story/%3a/x","story/%00/x","story/\0x","\ud800",new string('x',65536)}) Invalid(empty,new Dictionary<string,byte[]>{{name,[]}},[]);
    Invalid(empty,new(){["keep.bin"]=[]},[]); Invalid(empty,new(){["KEEP.BIN"]=[]},[]); Invalid(empty,new(){["new.xml"]=[],["NEW.XML"]=[]},[]);
    Invalid(empty,empty,["missing.bin"]); Invalid(empty,empty,["keep.bin","keep.bin"]);
    Invalid(new(){["keep.bin"]=[]},empty,["keep.bin"]); Invalid(empty,new(){["keep.bin"]=[]},["keep.bin"]);
    Invalid(new(){["keep.bin"]=[]},new(){["keep.bin"]=[]},[]); Invalid(new(){["missing.xml"]=[]},empty,[]);
    Invalid(empty,new(){["null.bin"]=null!},[]);
    Require(!Directory.EnumerateFiles(root,"*.tmp").Any(),"Invalid part plan leaked a temporary");
});
Check("New ZIP32 count and part-size limits reject before destination promotion",()=>
{
    var source=PathFor("limit-source"); File.WriteAllBytes(source,Build([])); var target=PathFor("limit-target"); File.WriteAllText(target,"retain",Encoding.UTF8); var hash=Hash(target);
    var added=Enumerable.Range(0,ushort.MaxValue).ToDictionary(i=>"parts/"+i+".xml",_=>Array.Empty<byte>());
    Reject(()=>PreservingZip.WriteCopy(source,target,empty,added,Array.Empty<string>(),true)); Require(Hash(target)==hash,"ZIP64 count limit replaced destination");
    added.Clear(); added["oversize.bin"]=new byte[128*1024*1024+1];
    Reject(()=>PreservingZip.WriteCopy(source,target,empty,added,Array.Empty<string>(),true)); Require(Hash(target)==hash,"Part size limit replaced destination");
});
Check("Source protection, unconfirmed replacement and unsupported source formats still apply",()=>
{
    var source=PathFor("protected"); File.WriteAllBytes(source,Build([new Part("keep.bin",[9,8,7],0,false,true,true)])); var hash=Hash(source);
    var added=new Dictionary<string,byte[]> { ["new.xml"]=Utf8("<new/>") };
    Reject(()=>PreservingZip.WriteCopy(source,source,empty,added,Array.Empty<string>(),true)); Require(Hash(source)==hash,"In-place part plan changed source");
    var target=PathFor("protected-target"); File.WriteAllText(target,"retain",Encoding.UTF8); var targetHash=Hash(target);
    Reject(()=>PreservingZip.WriteCopy(source,target,empty,added,Array.Empty<string>())); Require(Hash(target)==targetHash,"Unconfirmed replacement changed destination");
    var zip64=PathFor("zip64"); var bytes=File.ReadAllBytes(source); var end=End(bytes); Put16(bytes,end+8,ushort.MaxValue); Put16(bytes,end+10,ushort.MaxValue); File.WriteAllBytes(zip64,bytes);
    var unchanged=PathFor("zip64-unchanged"); PreservingZip.WriteCopy(zip64,unchanged,empty,empty,Array.Empty<string>()); Require(Hash(zip64)==Hash(unchanged),"Unsupported no-change passthrough changed bytes");
    Reject(()=>PreservingZip.WriteCopy(zip64,target,empty,added,Array.Empty<string>(),true)); Require(Hash(target)==targetHash,"Unsupported source edit replaced destination");
});
if(OperatingSystem.IsWindows()) Check("Real Windows sharing rejection keeps a structural plan retryable",()=>
{
    var source=PathFor("locked-source"); File.WriteAllBytes(source,Build([new Part("old.bin",[5,4,3],0,false,true,true)])); var sourceHash=Hash(source);
    var target=PathFor("locked-target"); File.WriteAllText(target,"Original target",Encoding.UTF8); var targetHash=Hash(target); var added=new Dictionary<string,byte[]> { ["new.xml"]=Utf8("<new/>") };
    using(var held=new FileStream(target,FileMode.Open,FileAccess.Read,FileShare.Read))
    {
        var rejected=false; try { PreservingZip.WriteCopy(source,target,empty,added,["old.bin"],true); }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { Require((e.HResult&0xffff) is 5 or 32 or 33,"Unexpected Windows lock error"); rejected=true; }
        Require(rejected && Hash(source)==sourceHash && Hash(target)==targetHash,"Lock rejection lost existing data");
    }
    PreservingZip.WriteCopy(source,target,empty,added,["old.bin"],true); Require(Read(target).Keys.SequenceEqual(new[]{"new.xml"}),"Structural plan retry failed");
    Require(!Directory.EnumerateFiles(root,"*.tmp").Any(),"Structural lock retry leaked temporary files");
});
Check("Supplied slide relationships and added XML parts reopen through the real project loader",()=>
{
    var source=PathFor("project-source"); var originalStory="<story><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></sceneLst></story>";
    var originalRels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Target='slides/one.xml' Type='urn:test:slide'/></Relationships>";
    using(var z=ZipFile.Open(source,ZipArchiveMode.Create))
    {
        void Add(string name,string content) { var e=z.CreateEntry(name,CompressionLevel.NoCompression); using var w=new StreamWriter(e.Open(),new UTF8Encoding(false)); w.Write(content); }
        Add("story/story.xml",originalStory); Add("story/_rels/story.xml.rels",originalRels);
        Add("story/slides/one.xml","<sld g='one' name='One'><shapeLst/></sld>"); Add("opaque.bin","Unknown content");
        Add("[Content_Types].xml","<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='bin' ContentType='application/octet-stream'/></Types>");
    }
    var hash=Hash(source); var target=PathFor("project-added"); var replacements=new Dictionary<string,byte[]>
    {
        ["story/story.xml"]=Utf8(originalStory.Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),
        ["story/_rels/story.xml.rels"]=Utf8(originalRels.Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))
    };
    var added=new Dictionary<string,byte[]> { ["story/slides/two.xml"]=Utf8("<sld g='two' name='Two'><shapeLst><textBox g='new-text' name='New text' zOrder='0'><loc l='10' t='10' r='110' b='50'/><text>New slide</text><plain>New slide</plain></textBox></shapeLst></sld>") };
    PreservingZip.WriteCopy(source,target,replacements,added,Array.Empty<string>());
    var project=StoryProject.Open(target); Require(project.Slides.Count==2 && project.Slides[1].Objects.Single().Text=="New slide","Added slide could not reopen");
    project.UpdateText(project.Slides[1].Objects.Single(),"Edited added slide"); var edited=PathFor("project-added-edited"); project.SaveCopy(edited);
    Require(StoryProject.Open(edited).Slides[1].Objects.Single().Text=="Edited added slide","Added source part could not be edited and saved");
    var removed=PathFor("project-removed"); PreservingZip.WriteCopy(target,removed,new Dictionary<string,byte[]>{["story/story.xml"]=Utf8(originalStory),["story/_rels/story.xml.rels"]=Utf8(originalRels)},empty,["story/slides/two.xml"]);
    Require(StoryProject.Open(removed).Slides.Count==1 && !Read(removed).ContainsKey("story/slides/two.xml") && Hash(source)==hash,"Removed slide/relationships or source preservation failed");
});
var report=new { timestamp_utc=DateTimeOffset.UtcNow,core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=cases.Count-failures,failed=failures,windows_sharing_executed=OperatingSystem.IsWindows(),cases,
    limitations="ZIP-level part plans only. Callers supply relationship/content-type changes. In-memory structural snapshots/model identity/Undo are checked separately by package-history; no creation controls or native compatibility are claimed here." };
CorpusPaths.WriteAllText(Path.Combine(projectRoot,"docs/package-parts-v012-check-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),Encoding.UTF8);
Console.WriteLine(JsonSerializer.Serialize(report));
if(failures==0) { if(!Path.GetFullPath(root).StartsWith(allowed+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new IOException("Unsafe fixture cleanup target"); Directory.Delete(root,true); }
return failures==0 ? 0 : 1;

static string Hash(string path) { using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f)); }
static Dictionary<string,byte[]> Read(string path) { using var z=ZipFile.Open(path,ZipArchiveMode.Read,Encoding.GetEncoding(437)); return z.Entries.ToDictionary(e=>e.FullName,e=>{using var s=e.Open();using var m=new MemoryStream();s.CopyTo(m);return m.ToArray();},StringComparer.Ordinal); }
static void VerifySurvivors(byte[] a,byte[] b,HashSet<string> removed,HashSet<string> replaced,Action<bool,string> require)
{
    require(b.AsSpan(0,12).SequenceEqual(a.AsSpan(0,12)),"Preamble changed");
    require(a.AsSpan(End(a)+22).SequenceEqual(b.AsSpan(End(b)+22)),"Archive comment changed");
    var after=Records(b);
    foreach(var entry in Records(a).Where(r=>!removed.Contains(r.Name)))
    {
        var target=after.Single(r=>r.Name==entry.Name); var ac=a.AsSpan(entry.CentralStart,entry.CentralLength).ToArray(); var bc=b.AsSpan(target.CentralStart,target.CentralLength).ToArray();
        Array.Clear(ac,42,4);Array.Clear(bc,42,4);
        if(replaced.Contains(entry.Name)) { Put16(ac,8,(ushort)(U16(ac,8)&~8)); Array.Clear(ac,16,12);Array.Clear(bc,16,12); }
        else require(a.AsSpan(entry.LocalStart,entry.RecordEnd-entry.LocalStart).SequenceEqual(b.AsSpan(target.LocalStart,entry.RecordEnd-entry.LocalStart)),"Untouched local record changed: "+entry.Name);
        require(ac.SequenceEqual(bc),"Unrelated central metadata changed: "+entry.Name);
    }
}
static List<EntryRecord> Records(byte[] bytes)
{
    var end=End(bytes);var position=(int)U32(bytes,end+16);var result=new List<EntryRecord>();
    for(var i=0;i<U16(bytes,end+10);i++)
    {
        var nameLength=U16(bytes,position+28);var size=46+nameLength+U16(bytes,position+30)+U16(bytes,position+32);var local=(int)U32(bytes,position+42);
        var name=((U16(bytes,position+8)&0x800)!=0?Encoding.UTF8:Encoding.GetEncoding(437)).GetString(bytes,position+46,nameLength);
        result.Add(new(name,position,size,local,local+30+U16(bytes,local+26)+U16(bytes,local+28),(int)U32(bytes,position+20)));position+=size;
    }
    var ordered=result.OrderBy(r=>r.LocalStart).ToArray();for(var i=0;i<ordered.Length;i++) ordered[i].RecordEnd=i+1<ordered.Length?ordered[i+1].LocalStart:(int)U32(bytes,end+16);return result;
}
static int End(byte[] bytes) { for(var i=bytes.Length-22;i>=0;i--) if(U32(bytes,i)==0x06054b50 && i+22+U16(bytes,i+20)==bytes.Length)return i;throw new InvalidDataException("Missing test end record"); }
static byte[] Build(Part[] parts)
{
    using var m=new MemoryStream();using var w=new BinaryWriter(m,Encoding.UTF8,true);w.Write(Encoding.ASCII.GetBytes("SC-PREAMBLE!"));
    var entries=new List<(Part Part,uint Offset,uint Crc,byte[] Data,byte[] Name)>();var extra=new byte[]{0xfe,0xca,3,0,1,2,3};
    for(var index=0;index<parts.Length;index++)
    {
        var p=parts[index];var offset=(uint)m.Position;var crc=Crc(p.Data);byte[] compressed;
        if(p.Method==0) compressed=p.Data;else{using var c=new MemoryStream();using(var d=new DeflateStream(c,CompressionLevel.Optimal,true))d.Write(p.Data);compressed=c.ToArray();}
        var name=(p.Utf8?Encoding.UTF8:Encoding.GetEncoding(437)).GetBytes(p.Name);var flags=(ushort)((p.Descriptor?8:0)|(p.Utf8?0x800:0));
        w.Write(0x04034b50u);w.Write((ushort)20);w.Write(flags);w.Write(p.Method);w.Write((ushort)0x6a4f);w.Write((ushort)0x5821);w.Write(p.Descriptor?0:crc);w.Write(p.Descriptor?0:(uint)compressed.Length);w.Write(p.Descriptor?0:(uint)p.Data.Length);w.Write((ushort)name.Length);w.Write((ushort)extra.Length);w.Write(name);w.Write(extra);w.Write(compressed);
        if(p.Descriptor){if(p.Signed)w.Write(0x08074b50u);w.Write(crc);w.Write((uint)compressed.Length);w.Write((uint)p.Data.Length);}w.Write(Encoding.ASCII.GetBytes("UNOWNED-GAP-"+index+"!"));entries.Add((p,offset,crc,compressed,name));
    }
    var central=(uint)m.Position;foreach(var e in entries.AsEnumerable().Reverse())
    {
        var flags=(ushort)((e.Part.Descriptor?8:0)|(e.Part.Utf8?0x800:0));var comment=Encoding.UTF8.GetBytes("entry comment");
        w.Write(0x02014b50u);w.Write((ushort)0x0314);w.Write((ushort)20);w.Write(flags);w.Write(e.Part.Method);w.Write((ushort)0x6a4f);w.Write((ushort)0x5821);w.Write(e.Crc);w.Write((uint)e.Data.Length);w.Write((uint)e.Part.Data.Length);w.Write((ushort)e.Name.Length);w.Write((ushort)extra.Length);w.Write((ushort)comment.Length);w.Write((ushort)0);w.Write((ushort)0x1234);w.Write(0x12345678u);w.Write(e.Offset);w.Write(e.Name);w.Write(extra);w.Write(comment);
    }
    var size=(uint)m.Position-central;var archiveComment=Encoding.UTF8.GetBytes("archive comment retained");w.Write(0x06054b50u);w.Write((ushort)0);w.Write((ushort)0);w.Write((ushort)entries.Count);w.Write((ushort)entries.Count);w.Write(size);w.Write(central);w.Write((ushort)archiveComment.Length);w.Write(archiveComment);w.Flush();return m.ToArray();
}
static uint Crc(byte[] data){uint c=uint.MaxValue;foreach(var b in data){c^=b;for(var i=0;i<8;i++)c=(c&1)!=0?(c>>1)^0xedb88320u:c>>1;}return ~c;}
static ushort U16(byte[] b,int p)=>BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(p,2));
static uint U32(byte[] b,int p)=>BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p,4));
static void Put16(byte[] b,int p,ushort value)=>BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(p,2),value);
sealed record Part(string Name,byte[] Data,ushort Method,bool Descriptor,bool Signed,bool Utf8);
sealed record EntryRecord(string Name,int CentralStart,int CentralLength,int LocalStart,int DataStart,int CompressedSize){public int RecordEnd{get;set;}}
