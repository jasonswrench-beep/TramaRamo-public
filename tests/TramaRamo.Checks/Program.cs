using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using TramaRamo.Core;

// Independent executable checks. No test framework or external packages.
if (args.Length > 0 && args[0] == "--probe-asset")
{
    Environment.ExitCode = AssetProbe.Run(args.Skip(1).ToArray());
    return;
}
if (args.Length > 0 && args[0] == "--expanded")
{
    Environment.ExitCode = ExpandedProjectChecks.Run(args.Skip(1).ToArray());
    return;
}
var options = CheckOptions.Parse(args);
var cases = new List<CaseResult>();
var output = Path.GetFullPath(options.Output);
Directory.CreateDirectory(output);
var runRoot = Path.Combine(output, "run-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(runRoot);
var sources = options.Inputs.SelectMany(path => Directory.Exists(path)
        ? Directory.EnumerateFiles(path, "*.story", SearchOption.AllDirectories)
        : new[] { path })
    .Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).Take(options.Limit).ToArray();
Checks.Require(sources.Length > 0, "No .story projects were found in the supplied inputs");
var edits = 0;
var geometryAndRenameChecked = false;

foreach (var source in sources)
{
    var number = cases.Count + 1;
    var result = new CaseResult { File = source };
    var owned = new List<string>();
    string? originalHash = null;
    try
    {
        originalHash = Checks.HashFile(source);
        result.OriginalSha256 = originalHash;
        if (!Checks.IsZip(source))
        {
            Checks.ExpectReadableRejection(() => StoryProject.Open(source), "legacy/non-ZIP .story");
            result.Status = "unsupported-rejected";
            result.Checks.Add("Unsupported legacy container rejected with an explanatory error");
        }
        else
        {
            var project = StoryProject.Open(source);
            result.Version = project.AppVersion;
            result.Slides = project.Slides.Count;
            result.EntryCount = project.EntryCount;
            Checks.Require(project.Slides.Count > 0, "No slide parts were exposed for a readable corpus project");
            Checks.Require(!project.IsDirty, "Opening an existing project marked it dirty");
            var noChange = Path.Combine(runRoot, $"{number:000}-unchanged.story");
            owned.Add(noChange);
            project.SaveCopy(noChange);
            Checks.Require(Checks.HashFile(noChange) == originalHash, "No-change SaveCopy was not byte identical");
            result.Checks.Add("Open and byte-identical no-change SaveCopy");

            // Refusal must happen before any source bytes are changed.
            Checks.ExpectRejection(() => project.SaveCopy(source, true), "overwriting the input");
            Checks.Require(Checks.HashFile(source) == originalHash, "Input changed after same-path SaveCopy refusal");
            result.Checks.Add("Source overwrite refused");

            var candidates = project.Slides.SelectMany(slide => slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)));
            var item = candidates.FirstOrDefault(item => item.IsEditableText && item.TextRuns.Any(run => !string.IsNullOrEmpty(run.Text)));
            if (item is not null && edits < options.MaxEdits)
            {
                var run = item.TextRuns.First(run => !string.IsNullOrEmpty(run.Text));
                var changedText = run.Text + " [StoryCanvas check: <&> \" ' Ω]";
                var identity = (item.Id, item.PartName, item.LayerId);
                project.UpdateTextRun(item, run.Index, changedText);
                Checks.Require(project.IsDirty && project.CanUndo, "Text edit did not record a dirty undoable change");
                project.Undo();
                Checks.Require(!project.IsDirty && project.PendingChanges == 0 && project.CanRedo,
                    "Undo before saving did not restore the original clean state");
                project.Redo();
                Checks.Require(project.IsDirty && project.CanUndo, "Redo before saving did not restore the text edit");
                var edited = Path.Combine(runRoot, $"{number:000}-edited.story");
                owned.Add(edited);
                project.SaveCopy(edited);
                var beforeParts = Checks.PartHashes(source);
                var afterParts = Checks.PartHashes(edited);
                Checks.Require(beforeParts.Keys.SequenceEqual(afterParts.Keys), "Package entry names or order changed");
                var changedParts = beforeParts.Keys.Where(name => beforeParts[name] != afterParts[name]).ToArray();
                Checks.Require(changedParts.Length == 1 && changedParts[0] == item.PartName,
                    "A text edit changed parts outside its slide: " + string.Join(", ", changedParts));
                Checks.Require(Checks.RelationshipProblems(source).SequenceEqual(Checks.RelationshipProblems(edited)),
                    "The edit introduced an unresolved internal relationship");
                Checks.Require(Checks.UnchangedRawEntriesPreserved(source, edited, item.PartName),
                    "Untouched ZIP records or central metadata changed beyond offsets");
                var reopened = StoryProject.Open(edited);
                var reopenedItem = reopened.Slides.SelectMany(slide => slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)))
                    .FirstOrDefault(value => value.Id == identity.Id && value.PartName == identity.PartName && value.LayerId == identity.LayerId);
                Checks.Require(reopenedItem is not null, "Edited text object was lost after reopening the saved .story");
                Checks.Require(reopenedItem!.TextRuns.First(value => value.Index == run.Index).Text == changedText,
                    "Unicode/XML-sensitive text did not survive reopening");
                result.Checks.Add("Text edit, escaping, reopening, and unrelated decoded/raw ZIP preservation");

                project.Undo();
                // SaveCopy marks the current state saved. Undo is now dirty relative to that copy,
                // even though its effective package content must equal the originally opened source.
                Checks.Require(project.PendingChanges == 0 && project.CanRedo, "Undo did not restore the original source state");
                var undone = Path.Combine(runRoot, $"{number:000}-undo.story");
                owned.Add(undone);
                project.SaveCopy(undone);
                Checks.Require(Checks.HashFile(undone) == originalHash, "Undo followed by SaveCopy did not restore every original byte");
                project.Redo();
                Checks.Require(project.IsDirty, "Redo did not restore the edit");
                var redone = Path.Combine(runRoot, $"{number:000}-redo.story");
                owned.Add(redone);
                project.SaveCopy(redone);
                Checks.Require(Checks.PartHashes(redone).SequenceEqual(afterParts), "Redo did not reproduce the saved member contents");
                result.Checks.Add("Undo restores original bytes; redo reproduces edited content");
                result.EditedPart = item.PartName;
                edits++;

                // A separate fresh project verifies the additional editing controls once.
                if (!geometryAndRenameChecked && item.CanResizeBounds && item.Width > 0 && item.Height > 0)
                {
                    var layoutProject = StoryProject.Open(source);
                    var layoutSlide = layoutProject.Slides.First(value => value.PartName == item.PartName);
                    var layoutItem = layoutSlide.Objects.Concat(layoutSlide.Layers.SelectMany(layer => layer.Objects))
                        .First(value => value.Id == identity.Id && value.LayerId == identity.LayerId);
                    const string newName = "StoryCanvas slide <&> Ω";
                    var newX = layoutItem.X + 2;
                    var newY = layoutItem.Y + 3;
                    var newWidth = layoutItem.Width + 4;
                    var newHeight = layoutItem.Height + 5;
                    layoutProject.RenameSlide(layoutSlide, newName);
                    // Resolve from the current project again after a model-rebuilding mutation.
                    layoutSlide = layoutProject.Slides.First(value => value.PartName == item.PartName);
                    layoutItem = layoutSlide.Objects.Concat(layoutSlide.Layers.SelectMany(layer => layer.Objects))
                        .First(value => value.Id == identity.Id && value.LayerId == identity.LayerId);
                    layoutProject.UpdateBounds(layoutItem, newX, newY, newWidth, newHeight);
                    var layoutCopy = Path.Combine(runRoot, $"{number:000}-layout.story");
                    owned.Add(layoutCopy);
                    layoutProject.SaveCopy(layoutCopy);
                    var layoutReopened = StoryProject.Open(layoutCopy);
                    var savedSlide = layoutReopened.Slides.First(value => value.PartName == item.PartName);
                    var savedItem = savedSlide.Objects.Concat(savedSlide.Layers.SelectMany(layer => layer.Objects))
                        .First(value => value.Id == identity.Id && value.LayerId == identity.LayerId);
                    Checks.Require(savedSlide.Name == newName, "Renamed slide title did not survive saving/reopening");
                    Checks.Require(Math.Abs(savedItem.X - newX) < 0.0001 && Math.Abs(savedItem.Y - newY) < 0.0001 &&
                        Math.Abs(savedItem.Width - newWidth) < 0.0001 && Math.Abs(savedItem.Height - newHeight) < 0.0001,
                        "Edited object bounds did not survive saving/reopening");
                    result.Checks.Add("Slide rename and object geometry survive a separate round trip");
                    geometryAndRenameChecked = true;
                }
            }
            else
            {
                result.Checks.Add(item is null ? "No supported editable text run exposed" : "Edit limit reached; open/no-change checks only");
            }
            result.Status = "passed";
        }
    }
    catch (Exception error)
    {
        result.Status = "failed";
        result.Error = error.GetType().Name + ": " + error.Message;
    }
    finally
    {
        result.SourceUnchanged = originalHash is not null && File.Exists(source) && Checks.HashFile(source) == originalHash;
        if (!result.SourceUnchanged)
        {
            result.Status = "failed";
            result.Error = (result.Error ?? "") + "; SOURCE CONTENTS CHANGED OR BECAME UNREADABLE";
        }
        if (!options.KeepOutputs)
            foreach (var path in owned)
                if (File.Exists(path)) File.Delete(path); // Only exact files created by this run.
    }
    cases.Add(result);
    Console.WriteLine($"{result.Status}: {Path.GetFileName(source)}" + (result.Error is null ? "" : " — " + result.Error));
}

var malformedResults = new List<object>();
foreach (var kind in new[] { "not-zip", "missing-story", "malformed-xml", "duplicate-part", "unsafe-path", "dtd" })
{
    var fixture = Path.Combine(runRoot, "malformed-" + kind + ".story");
    try
    {
        Checks.CreateMalformed(fixture, kind);
        Checks.ExpectReadableRejection(() => StoryProject.Open(fixture), kind);
        malformedResults.Add(new { kind, status = "passed" });
    }
    catch (Exception error)
    {
        malformedResults.Add(new { kind, status = "failed", error = error.Message });
    }
    finally
    {
        if (!options.KeepOutputs && File.Exists(fixture)) File.Delete(fixture);
    }
}

var suiteErrors = new List<string>();
var regressions = new List<object>();
var regressionPaths = new[] { Path.Combine(runRoot, "cp437-label.story"), Path.Combine(runRoot, "cp437-label-edited.story") };
try
{
    Checks.CreateCp437Fixture(regressionPaths[0]);
    var fixtureHash = Checks.HashFile(regressionPaths[0]);
    var fixtureProject = StoryProject.Open(regressionPaths[0]);
    const string fixturePart = "story/slides/caf\u00e9.xml";
    const string fixtureMedia = "story/media/caf\u00e9.bin";
    var slide = fixtureProject.Slides.Single();
    Checks.Require(slide.PartName == fixturePart, "CP437 slide filename was not decoded correctly");
    Checks.Require(fixtureProject.Media.Single().PartName == fixtureMedia && fixtureProject.GetMediaBytes(fixtureMedia)!.SequenceEqual(new byte[] { 1, 2, 3, 4 }),
        "CP437 media filename or deferred media read was not preserved");
    var label = slide.Objects.Single(item => item.Id == "plain-label");
    Checks.Require(label.Text == "Continue & confirm \u03a9" && label.IsEditableText && label.TextRuns.Count == 1,
        "Direct plain-string label was not exposed as a single editable run");
    var incomplete = slide.Objects.Single(item => item.Id == "incomplete-bounds");
    Checks.ExpectReadableRejection(() => fixtureProject.UpdateBounds(incomplete, 1, 2, 30, 40), "incomplete object bounds");
    Checks.Require(!fixtureProject.IsDirty, "Rejected incomplete bounds changed the project");
    var editable = slide.Objects.Single(item => item.Id == "editable");
    fixtureProject.UpdateTextRun(editable, 0, "CP437 edited \u03a9");
    label = fixtureProject.Slides.Single().Objects.Single(item => item.Id == "plain-label");
    fixtureProject.UpdateTextRun(label, 0, "Plain label edited\n<&> \u03a9");
    fixtureProject.SaveCopy(regressionPaths[1]);
    var reopened = StoryProject.Open(regressionPaths[1]);
    Checks.Require(reopened.Slides.Single().Objects.Single(item => item.Id == "editable").Text == "CP437 edited \u03a9",
        "Edited CP437-named slide did not reopen with its new text");
    Checks.Require(reopened.Slides.Single().Objects.Single(item => item.Id == "plain-label").Text == "Plain label edited\n<&> \u03a9",
        "Edited direct plain-string label did not survive multiline save/reopen");
    Checks.Require(Checks.UnchangedRawEntriesPreserved(regressionPaths[0], regressionPaths[1], fixturePart),
        "Editing a CP437-named slide changed unrelated raw ZIP records");
    Checks.Require(Checks.HashFile(regressionPaths[0]) == fixtureHash, "Synthetic source changed");
    regressions.Add(new { kind = "cp437-plain-label-incomplete-bounds", status = "passed" });
}
catch (Exception error)
{
    regressions.Add(new { kind = "cp437-plain-label-incomplete-bounds", status = "failed", error = error.Message });
    suiteErrors.Add("CP437/plain-label/incomplete-bounds regression: " + error.Message);
}
finally
{
    if (!options.KeepOutputs)
        foreach (var path in regressionPaths)
            if (File.Exists(path)) File.Delete(path);
}
if (options.MaxEdits > 0 && cases.Any(item => item.Status == "passed") && edits == 0)
    suiteErrors.Add("No editable text round trip was exercised");
var failures = cases.Count(item => item.Status == "failed") + malformedResults.Count(item => JsonSerializer.Serialize(item).Contains("\"status\":\"failed\"")) + suiteErrors.Count;
var report = new
{
    timestamp_utc = DateTimeOffset.UtcNow,
    inputs = sources.Length,
    passed = cases.Count(item => item.Status == "passed"),
    unsupported_rejected = cases.Count(item => item.Status == "unsupported-rejected"),
    edited_projects = edits,
    geometry_and_rename_roundtrip = geometryAndRenameChecked,
    failures,
    suite_errors = suiteErrors,
    native_storyline_reopen = "not verified by this harness; an independent native-app gate is required",
    run_directory = runRoot,
    cases,
    malformed = malformedResults,
    regressions
};
var reportPath = Path.Combine(output, "checks-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".json");
File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Results: {reportPath}");
Console.WriteLine($"{sources.Length} source projects; {edits} text round trips; {failures} failures.");
Environment.ExitCode = failures == 0 ? 0 : 1;

sealed class CaseResult
{
    public string File { get; set; } = "";
    public string Status { get; set; } = "not-run";
    public string? Version { get; set; }
    public int Slides { get; set; }
    public int EntryCount { get; set; }
    public string? OriginalSha256 { get; set; }
    public string? EditedPart { get; set; }
    public bool SourceUnchanged { get; set; }
    public List<string> Checks { get; } = new();
    public string? Error { get; set; }
}

sealed class CheckOptions
{
    public List<string> Inputs { get; } = new();
    public string Output { get; private set; } = Path.GetFullPath("check-results");
    public int Limit { get; private set; } = int.MaxValue;
    public int MaxEdits { get; private set; } = int.MaxValue;
    public bool KeepOutputs { get; private set; }
    public static CheckOptions Parse(string[] args)
    {
        var result = new CheckOptions();
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--corpus": result.Inputs.Add(CorpusPaths.Resolve(args[++index])); break;
                case "--output": case "--out": result.Output = args[++index]; break;
                case "--limit": result.Limit = int.Parse(args[++index]); break;
                case "--max-edits": result.MaxEdits = int.Parse(args[++index]); break;
                case "--keep": result.KeepOutputs = true; break;
                default:
                    if (args[index].StartsWith("--")) throw new ArgumentException("Unknown option " + args[index]);
                    result.Inputs.Add(CorpusPaths.Resolve(args[index])); break;
            }
        }
        if (result.Inputs.Count == 0) result.Inputs.Add(CorpusPaths.Resolve(@"{cmm125-2017}"));
        return result;
    }
}

static class Checks
{
    static Checks() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    private static Encoding LegacyZipEncoding => Encoding.GetEncoding(437);
    public static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static string HashFile(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    public static bool IsZip(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> bytes = stackalloc byte[4];
        return stream.Read(bytes) == 4 && bytes[0] == 'P' && bytes[1] == 'K';
    }
    public static void ExpectRejection(Action action, string context)
    {
        try { action(); }
        catch (Exception error) when (error is not NullReferenceException && !string.IsNullOrWhiteSpace(error.Message)) { return; }
        throw new InvalidOperationException("Expected rejection for " + context);
    }
    public static void ExpectReadableRejection(Action action, string context)
    {
        try { action(); }
        catch (Exception error) when (error is not NullReferenceException && error is not KeyNotFoundException && !string.IsNullOrWhiteSpace(error.Message)) { return; }
        throw new InvalidOperationException("Expected a readable unsupported/malformed message for " + context);
    }
    public static Dictionary<string, string> PartHashes(string path)
    {
        using var zip = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: LegacyZipEncoding);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            using var stream = entry.Open();
            result.Add(entry.FullName, Convert.ToHexString(SHA256.HashData(stream)));
        }
        return result;
    }
    public static string[] RelationshipProblems(string path)
    {
        using var zip = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: LegacyZipEncoding);
        var names = zip.Entries.Select(entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var entry in zip.Entries.Where(entry => entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 32 * 1024 * 1024 });
            var document = XDocument.Load(reader);
            var split = entry.FullName.LastIndexOf("/_rels/", StringComparison.Ordinal);
            var basePart = entry.FullName == "_rels/.rels" ? "" : split >= 0 ? entry.FullName[..split] + "/" : "";
            foreach (var relationship in document.Root!.Elements())
            {
                var target = (string?)relationship.Attribute("Target") ?? "";
                if ((string?)relationship.Attribute("TargetMode") == "External" || Uri.TryCreate(target, UriKind.Absolute, out var absolute) && !target.StartsWith('/')) continue;
                var uri = new Uri(new Uri("https://storycanvas.invalid/" + basePart), target);
                var resolved = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');
                if (!names.Contains(resolved)) problems.Add(entry.FullName + "#" + (string?)relationship.Attribute("Id") + " -> " + resolved);
            }
        }
        return problems.Order(StringComparer.Ordinal).ToArray();
    }
    public static bool UnchangedRawEntriesPreserved(string before, string after, string changedPart)
    {
        var left = RawEntries(before);
        var right = RawEntries(after);
        if (!left.Keys.SequenceEqual(right.Keys)) return false;
        foreach (var name in left.Keys.Where(name => name != changedPart))
            if (!left[name].LocalRecord.SequenceEqual(right[name].LocalRecord) || !left[name].CentralRecord.SequenceEqual(right[name].CentralRecord)) return false;
        return true;
    }
    private sealed record RawEntry(byte[] LocalRecord, byte[] CentralRecord);
    private static Dictionary<string, RawEntry> RawEntries(string path)
    {
        var data = File.ReadAllBytes(path);
        var eocd = -1;
        for (var i = data.Length - 22; i >= Math.Max(0, data.Length - 65557); i--)
            if (U32(data, i) == 0x06054b50 && i + 22 + U16(data, i + 20) == data.Length) { eocd = i; break; }
        Require(eocd >= 0, "Cannot locate ZIP end record");
        var count = U16(data, eocd + 10);
        var centralOffset = checked((int)U32(data, eocd + 16));
        var position = centralOffset;
        var central = new List<(string Name, int Local, byte[] Record)>();
        for (var i = 0; i < count; i++)
        {
            Require(U32(data, position) == 0x02014b50, "Invalid central record");
            var nameSize = U16(data, position + 28);
            var length = 46 + nameSize + U16(data, position + 30) + U16(data, position + 32);
            var nameEncoding = (U16(data, position + 8) & 0x800) != 0 ? Encoding.UTF8 : LegacyZipEncoding;
            var name = nameEncoding.GetString(data, position + 46, nameSize);
            var local = checked((int)U32(data, position + 42));
            var record = data.AsSpan(position, length).ToArray();
            record.AsSpan(42, 4).Clear(); // This is the only allowed central change for an untouched member.
            central.Add((name, local, record));
            position += length;
        }
        var sortedOffsets = central.Select(item => item.Local).Append(centralOffset).Order().ToArray();
        var result = new Dictionary<string, RawEntry>(StringComparer.Ordinal);
        foreach (var item in central)
        {
            var next = sortedOffsets[Array.IndexOf(sortedOffsets, item.Local) + 1];
            result.Add(item.Name, new RawEntry(data.AsSpan(item.Local, next - item.Local).ToArray(), item.Record));
        }
        return result;
    }
    private static ushort U16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));
    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
    public static void CreateCp437Fixture(string path)
    {
        using (var file = new FileStream(path, FileMode.CreateNew))
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: false, entryNameEncoding: LegacyZipEncoding))
        {
            void Add(string name, string text) { using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); writer.Write(text); }
            Add("story/story.xml", "<story><sceneLst /></story>");
            var rich = new XElement("Document", new XElement("Paragraph", new XElement("Span", new XAttribute("Text", "Original"), new XElement("Style", new XAttribute("FontFamily", "Arial"))))).ToString(SaveOptions.DisableFormatting);
            XElement Shape(string id, XElement location, string text, bool plainMirror = false) => new("textBox", new XAttribute("g", id), location, new XElement("text", text), plainMirror ? new XElement("plain", "Original") : null);
            var slide = new XElement("sld", new XAttribute("g", "fixture-slide"), new XAttribute("name", "Fixture"), new XElement("shapeLst",
                Shape("plain-label", XElement.Parse("<loc l='0' t='0' r='200' b='30'/>"), "Continue & confirm \u03a9"),
                Shape("incomplete-bounds", XElement.Parse("<loc l='0' t='40' r='200'/>"), "Read only geometry"),
                Shape("editable", XElement.Parse("<loc l='0' t='90' r='200' b='120'/>"), rich, true)));
            Add("story/slides/caf\u00e9.xml", slide.ToString(SaveOptions.DisableFormatting));
            using var media = zip.CreateEntry("story/media/caf\u00e9.bin").Open();
            media.Write(new byte[] { 1, 2, 3, 4 });
        }
        var data = File.ReadAllBytes(path);
        var cp437Name = LegacyZipEncoding.GetBytes("story/slides/caf\u00e9.xml");
        var foundLegacyName = false;
        for (var position = 0; position <= data.Length - 46; position++)
            if (U32(data, position) == 0x02014b50 && U16(data, position + 28) == cp437Name.Length &&
                position + 46 + cp437Name.Length <= data.Length && data.AsSpan(position + 46, cp437Name.Length).SequenceEqual(cp437Name))
                foundLegacyName |= (U16(data, position + 8) & 0x800) == 0;
        Require(foundLegacyName, "Synthetic fixture did not contain an actual non-UTF8 CP437 ZIP name");
    }
    public static void CreateMalformed(string path, string kind)
    {
        if (kind == "not-zip") { File.WriteAllText(path, "This is not a Storyline project."); return; }
        using var file = new FileStream(path, FileMode.CreateNew);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        void Add(string name, string text) { using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); writer.Write(text); }
        const string empty = "<?xml version=\"1.0\" encoding=\"utf-8\"?><story><sceneLst /></story>";
        switch (kind)
        {
            case "missing-story": Add("notes.txt", "missing main project part"); break;
            case "malformed-xml": Add("story/story.xml", "<story><broken></story>"); break;
            case "duplicate-part": Add("story/story.xml", empty); Add("story/story.xml", empty); break;
            case "unsafe-path": Add("story/story.xml", empty); Add("../outside.txt", "must not extract"); break;
            case "dtd": Add("story/story.xml", "<!DOCTYPE story [<!ENTITY xxe SYSTEM 'file:///must-not-read'>]><story>&xxe;</story>"); break;
            default: throw new ArgumentException(kind);
        }
    }
}
