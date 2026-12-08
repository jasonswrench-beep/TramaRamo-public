using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using TramaRamo.Core;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var temporaryParent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "StoryCanvasPackageChecks"));
var root = Path.Combine(temporaryParent, Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var checks = new List<string>();
void Check(bool value, string name)
{
    if (!value) throw new Exception("FAILED: " + name);
    checks.Add(name);
}
void Reject(Action action, string name)
{
    try { action(); } catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException or ArgumentException)
    { checks.Add(name); return; }
    throw new Exception("FAILED (not rejected): " + name);
}
string NewPath(string name) => Path.Combine(root, name);
var cases = new[]
{
    new[] { new Part("story/slide.xml", Encoding.UTF8.GetBytes("<slide>Original</slide>"), 8, false, true, true), new Part("story/media/untouched.bin", Enumerable.Range(0, 1024).Select(n => (byte)(n % 251)).ToArray(), 8, false, true, true) },
    new[] { new Part("story/slide.xml", Encoding.UTF8.GetBytes("Stored original"), 0, false, true, true), new Part("story/media/untouched.bin", [0, 1, 2, 3, 255], 0, false, true, true) },
    new[] { new Part("story/slide.xml", Encoding.UTF8.GetBytes("Signed descriptor"), 8, true, true, true), new Part("story/media/untouched.bin", [8, 7, 6, 5], 8, true, true, true) },
    new[] { new Part("story/slide.xml", Encoding.UTF8.GetBytes("Unsigned descriptor"), 8, true, false, true), new Part("story/media/untouched.bin", [1, 2, 3, 4, 5], 0, true, false, true) },
    new[] { new Part("story/caf\u00e9.xml", Encoding.UTF8.GetBytes("Legacy filename"), 8, true, true, false), new Part("story/media/untouched.bin", [0, 255, 0, 255], 8, false, true, true) },
};
for (var n = 0; n < cases.Length; n++)
{
    var source = NewPath($"synthetic-{n}.story");
    var original = Build(cases[n]);
    File.WriteAllBytes(source, original);
    var copy = NewPath($"unchanged-{n}.story");
    PreservingZip.WriteCopy(source, copy, new Dictionary<string, byte[]>());
    Check(original.SequenceEqual(File.ReadAllBytes(copy)), $"case {n}: no-change byte identity");
    var output = NewPath($"edited-{n}.story");
    var replacement = Encoding.UTF8.GetBytes("<slide>Changed &amp; Unicode \u03a9, \u4e2d\u6587, \ud83d\ude42\n" + new string('x', 7000) + "</slide>");
    var replacements = new Dictionary<string, byte[]> { [cases[n][0].Name] = replacement };
    PreservingZip.WriteCopy(source, output, replacements);
    Check(original.SequenceEqual(File.ReadAllBytes(source)), $"case {n}: source unchanged");
    VerifyContents(source, output, replacements, Check);
    VerifyRaw(source, output, replacements.Keys.ToHashSet(), Check);
    Check(File.ReadAllBytes(output).Take(12).SequenceEqual(original.Take(12)), $"case {n}: preamble unchanged");
    Check(File.ReadAllBytes(output)[^34..].SequenceEqual(original[^34..]), $"case {n}: EOCD comment unchanged");
    var multiple = NewPath($"multiple-{n}.story");
    var all = cases[n].ToDictionary(p => p.Name, p => Encoding.UTF8.GetBytes("replacement for " + p.Name));
    PreservingZip.WriteCopy(source, multiple, all);
    VerifyContents(source, multiple, all, Check);
    VerifyRaw(source, multiple, all.Keys.ToHashSet(), Check);
    Reject(() => PreservingZip.WriteCopy(source, source, replacements, true), $"case {n}: in-place save rejected");
    Reject(() => PreservingZip.WriteCopy(source, output, replacements), $"case {n}: unconfirmed overwrite rejected");
    PreservingZip.WriteCopy(source, output, replacements, true);
    VerifyContents(source, output, replacements, Check);
}

var ordinary = NewPath("synthetic-0.story");
var badOutput = NewPath("should-not-exist.story");
Reject(() => PreservingZip.WriteCopy(ordinary, badOutput, new Dictionary<string, byte[]> { ["missing.xml"] = [1] }), "unknown replacement rejected");
Check(!File.Exists(badOutput), "rejected save creates no destination");

// Unsupported methods in an untouched part must survive without decoding.
var unknownMethod = NewPath("unknown-method.story");
File.WriteAllBytes(unknownMethod, Build([new Part("known.xml", Encoding.UTF8.GetBytes("known"), 8, false, true, true), new Part("opaque.bin", [0, 255, 4, 88], 99, false, true, true)]));
var unknownOutput = NewPath("unknown-method-edited.story");
PreservingZip.WriteCopy(unknownMethod, unknownOutput, new Dictionary<string, byte[]> { ["known.xml"] = Encoding.UTF8.GetBytes("updated") });
VerifyRaw(unknownMethod, unknownOutput, new HashSet<string> { "known.xml" }, Check);
Reject(() => PreservingZip.WriteCopy(unknownMethod, badOutput, new Dictionary<string, byte[]> { ["opaque.bin"] = [4, 5, 6] }), "replacing an unsupported compression method is refused");
if (OperatingSystem.IsWindows())
    Reject(() => PreservingZip.WriteCopy(ordinary, ordinary.ToUpperInvariant(), new Dictionary<string, byte[]>(), true), "case-insensitive Windows input collision rejected");

foreach (var mutation in new[] { "zip64", "encrypted", "multidisk", "duplicate", "trailing", "descriptor" })
{
    byte[] bad;
    if (mutation == "duplicate") bad = Build([new Part("same", [1], 8, false, true, true), new Part("same", [2], 8, false, true, true)]);
    else if (mutation == "descriptor")
    {
        bad = Build(cases[2]);
        var record = ReadEntries(bad).First(e => e.Name == cases[2][0].Name);
        bad[record.DataStart + record.CompressedSize + 4] ^= 1;
    }
    else
    {
        bad = File.ReadAllBytes(ordinary);
        var end = FindEnd(bad);
        var cd = (int)U32(bad, end + 16);
        if (mutation == "zip64") Put32(bad, end + 16, uint.MaxValue);
        else if (mutation == "encrypted") Put16(bad, cd + 8, (ushort)(U16(bad, cd + 8) | 1));
        else if (mutation == "multidisk") Put16(bad, end + 4, 1);
        else bad = [.. bad, 1, 2, 3];
    }
    var path = NewPath(mutation + ".story");
    File.WriteAllBytes(path, bad);
    var destination = NewPath(mutation + "-destination.story");
    var sentinel = Encoding.UTF8.GetBytes("existing destination must survive failure");
    File.WriteAllBytes(destination, sentinel);
    var key = mutation == "duplicate" ? "same" : cases[0][0].Name;
    Reject(() => PreservingZip.WriteCopy(path, destination, new Dictionary<string, byte[]> { [key] = [9, 9] }, true), mutation + " editing rejected");
    Check(File.ReadAllBytes(destination).SequenceEqual(sentinel), mutation + ": failed edit preserves existing destination");
    var unchanged = NewPath(mutation + "-unchanged.story");
    PreservingZip.WriteCopy(path, unchanged, new Dictionary<string, byte[]>());
    Check(File.ReadAllBytes(unchanged).SequenceEqual(bad), mutation + ": no-change passthrough is exact");
}

var assessment = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../work/storyline-inspection/assessment-original.story"));
// Running from bin/Debug/net10.0: repository work folder is a sibling of StoryCanvas.
if (!File.Exists(assessment)) assessment = CorpusPaths.Resolve(@"{chatgpt-workspace}\{project}\work\storyline-inspection\assessment-original.story");
if (File.Exists(assessment))
{
    var first = NewPath("assessment-copy.story");
    PreservingZip.WriteCopy(assessment, first, new Dictionary<string, byte[]>());
    Check(File.ReadAllBytes(assessment).SequenceEqual(File.ReadAllBytes(first)), "real assessment: no-change byte identity");
    using var zip = ZipFile.OpenRead(assessment);
    using var data = zip.GetEntry("story/slides/slide.xml")!.Open();
    using var reader = new StreamReader(data, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
    var slide = reader.ReadToEnd();
    var phrase = "describe your level of competence";
    Check(slide.Split(phrase).Length == 3, "real assessment: admitted rich/plain phrase mirrors");
    var replacement = Encoding.UTF8.GetBytes(slide.Replace(phrase, "indicate your level of competence", StringComparison.Ordinal));
    // The original part has no BOM. Preserve the exact existing bytes except the phrase.
    var edited = NewPath("assessment-edited.story");
    var replacements = new Dictionary<string, byte[]> { ["story/slides/slide.xml"] = replacement };
    PreservingZip.WriteCopy(assessment, edited, replacements);
    VerifyContents(assessment, edited, replacements, Check);
    VerifyRaw(assessment, edited, replacements.Keys.ToHashSet(), Check);
}
Check(!Directory.EnumerateFiles(root, "*.tmp").Any(), "no owned temporary files left after success or failure");
if (!Path.GetFullPath(root).StartsWith(temporaryParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new IOException("Cleanup target escaped the owned temporary parent.");
Directory.Delete(root, recursive: true);
Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { passed = checks.Count, failed = 0, cases = checks, artifacts_cleaned = true, check_assembly_sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(typeof(PreservingZip).Assembly.Location))) }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

static void VerifyContents(string source, string output, Dictionary<string, byte[]> replacements, Action<bool, string> check)
{
    using var a = ZipFile.Open(source, ZipArchiveMode.Read, Encoding.GetEncoding(437));
    using var b = ZipFile.Open(output, ZipArchiveMode.Read, Encoding.GetEncoding(437));
    check(a.Entries.Select(e => e.FullName).SequenceEqual(b.Entries.Select(e => e.FullName)), "central entry order unchanged");
    foreach (var entry in a.Entries)
    {
        var target = b.GetEntry(entry.FullName)!;
        using var t = target.Open(); using var destination = new MemoryStream(); t.CopyTo(destination);
        byte[] expected;
        if (!replacements.TryGetValue(entry.FullName, out expected!))
        { using var s = entry.Open(); using var data = new MemoryStream(); s.CopyTo(data); expected = data.ToArray(); }
        check(expected.SequenceEqual(destination.ToArray()), "decoded content: " + entry.FullName);
        check(entry.ExternalAttributes == target.ExternalAttributes, "external attributes: " + entry.FullName);
        check(entry.LastWriteTime == target.LastWriteTime, "timestamp: " + entry.FullName);
    }
}
static void VerifyRaw(string source, string output, HashSet<string> changed, Action<bool, string> check)
{
    var a = File.ReadAllBytes(source); var b = File.ReadAllBytes(output);
    var ae = ReadEntries(a); var be = ReadEntries(b);
    foreach (var item in ae)
    {
        var target = be.Single(e => e.Name == item.Name);
        var originalCentral = a.AsSpan(item.CentralStart, item.CentralLength).ToArray();
        var targetCentral = b.AsSpan(target.CentralStart, target.CentralLength).ToArray();
        Array.Clear(originalCentral, 42, 4); Array.Clear(targetCentral, 42, 4);
        if (changed.Contains(item.Name))
        {
            // Sizes, CRC and descriptor flag are the only intended central changes.
            Put16(originalCentral, 8, (ushort)(U16(originalCentral, 8) & ~8));
            Array.Clear(originalCentral, 16, 12); Array.Clear(targetCentral, 16, 12);
            check((U16(b, target.LocalStart + 6) & 8) == 0, "changed descriptor flag removed: " + item.Name);
        }
        else
        {
            check(a.AsSpan(item.LocalStart, item.RecordEnd - item.LocalStart).SequenceEqual(b.AsSpan(target.LocalStart, target.RecordEnd - target.LocalStart)), "untouched local record and compressed bytes: " + item.Name);
        }
        check(originalCentral.SequenceEqual(targetCentral), "central metadata preserved: " + item.Name);
    }
}
static List<Record> ReadEntries(byte[] data)
{
    var end = FindEnd(data); var cd = (int)U32(data, end + 16); var count = U16(data, end + 10); var entries = new List<Record>();
    for (var i = 0; i < count; i++)
    {
        var length = 46 + U16(data, cd + 28) + U16(data, cd + 30) + U16(data, cd + 32);
        var encoding = (U16(data, cd + 8) & 0x800) != 0 ? Encoding.UTF8 : Encoding.GetEncoding(437);
        var name = encoding.GetString(data, cd + 46, U16(data, cd + 28));
        var local = (int)U32(data, cd + 42); var start = local + 30 + U16(data, local + 26) + U16(data, local + 28);
        entries.Add(new Record(name, cd, length, local, start, (int)U32(data, cd + 20)));
        cd += length;
    }
    var ordered = entries.OrderBy(e => e.LocalStart).ToList();
    for (var i = 0; i < ordered.Count; i++) ordered[i].RecordEnd = i + 1 < ordered.Count ? ordered[i + 1].LocalStart : (int)U32(data, end + 16);
    return entries;
}
static int FindEnd(byte[] data)
{
    for (var i = data.Length - 22; i >= 0; i--)
        if (U32(data, i) == 0x06054b50 && i + 22 + U16(data, i + 20) == data.Length) return i;
    throw new Exception("Missing test end record");
}
static byte[] Build(Part[] parts)
{
    using var output = new MemoryStream(); using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
    writer.Write(Encoding.ASCII.GetBytes("SC-PREAMBLE!"));
    var records = new List<(Part Part, uint Offset, uint Crc, byte[] Compressed, byte[] Name)>();
    var extra = new byte[] { 0xfe, 0xca, 3, 0, 1, 2, 3 };
    foreach (var part in parts)
    {
        var offset = checked((uint)output.Position); var crc = Crc(part.Data); byte[] compressed;
        if (part.Method == 0) compressed = part.Data;
        else { using var m = new MemoryStream(); using (var z = new DeflateStream(m, CompressionLevel.Optimal, true)) z.Write(part.Data); compressed = m.ToArray(); }
        var name = (part.Utf8 ? Encoding.UTF8 : Encoding.GetEncoding(437)).GetBytes(part.Name);
        var flags = (ushort)((part.Descriptor ? 8 : 0) | (part.Utf8 ? 0x800 : 0));
        writer.Write(0x04034b50u); writer.Write((ushort)20); writer.Write(flags); writer.Write(part.Method); writer.Write((ushort)0x6a4f); writer.Write((ushort)0x5821);
        writer.Write(part.Descriptor ? 0 : crc); writer.Write(part.Descriptor ? 0 : checked((uint)compressed.Length)); writer.Write(part.Descriptor ? 0 : checked((uint)part.Data.Length));
        writer.Write((ushort)name.Length); writer.Write((ushort)extra.Length); writer.Write(name); writer.Write(extra); writer.Write(compressed);
        if (part.Descriptor) { if (part.Signed) writer.Write(0x08074b50u); writer.Write(crc); writer.Write((uint)compressed.Length); writer.Write((uint)part.Data.Length); }
        writer.Write(Encoding.ASCII.GetBytes("PAD!"));
        records.Add((part, offset, crc, compressed, name));
    }
    var central = checked((uint)output.Position);
    foreach (var record in records.AsEnumerable().Reverse())
    {
        var flags = (ushort)((record.Part.Descriptor ? 8 : 0) | (record.Part.Utf8 ? 0x800 : 0)); var comment = Encoding.UTF8.GetBytes("entry comment");
        writer.Write(0x02014b50u); writer.Write((ushort)0x0314); writer.Write((ushort)20); writer.Write(flags); writer.Write(record.Part.Method); writer.Write((ushort)0x6a4f); writer.Write((ushort)0x5821);
        writer.Write(record.Crc); writer.Write((uint)record.Compressed.Length); writer.Write((uint)record.Part.Data.Length); writer.Write((ushort)record.Name.Length); writer.Write((ushort)extra.Length); writer.Write((ushort)comment.Length); writer.Write((ushort)0); writer.Write((ushort)0x1234); writer.Write(0x12345678u); writer.Write(record.Offset); writer.Write(record.Name); writer.Write(extra); writer.Write(comment);
    }
    var size = checked((uint)output.Position - central); var archiveComment = Encoding.UTF8.GetBytes("archive comment retained exactly!");
    writer.Write(0x06054b50u); writer.Write((ushort)0); writer.Write((ushort)0); writer.Write((ushort)records.Count); writer.Write((ushort)records.Count); writer.Write(size); writer.Write(central); writer.Write((ushort)archiveComment.Length); writer.Write(archiveComment); writer.Flush(); return output.ToArray();
}
static uint Crc(byte[] data)
{
    uint crc = uint.MaxValue;
    foreach (var item in data) { crc ^= item; for (var n = 0; n < 8; n++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320u : crc >> 1; }
    return ~crc;
}
static ushort U16(byte[] d, int p) => BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(p, 2));
static uint U32(byte[] d, int p) => BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(p, 4));
static void Put16(byte[] d, int p, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(p, 2), v);
static void Put32(byte[] d, int p, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(p, 4), v);
sealed record Part(string Name, byte[] Data, ushort Method, bool Descriptor, bool Signed, bool Utf8);
sealed record Record(string Name, int CentralStart, int CentralLength, int LocalStart, int DataStart, int CompressedSize) { public int RecordEnd { get; set; } }
