using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using TramaRamo.Core;

// An independent source-package view; it does not use Core's parser to determine expected counts.
static class ExpandedProjectChecks
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static Encoding ZipEncoding => Encoding.GetEncoding(437);
    public static int Run(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string Option(string key, string fallback) { var index = Array.IndexOf(args, key); return index < 0 ? fallback : args[index + 1]; }
        var discoveryPath = Path.GetFullPath(Option("--discovery", "docs/expanded-project-discovery.json"));
        var reportPath = Path.GetFullPath(Option("--report", "docs/expanded-project-check-results.json"));
        var output = Path.GetFullPath(Option("--output", "check-results/expanded-projects"));
        var work = Path.Combine(output, "run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        var discovery = JsonNode.Parse(File.ReadAllText(discoveryPath))!;
        var inputs = discovery["projects"]!.AsArray().Where(row => row!["skip_reason"] is null).Take(int.Parse(Option("--limit", int.MaxValue.ToString()))).ToArray();
        var results = new List<ExpandedResult>();
        foreach (var input in inputs)
        {
            var path = CorpusPaths.Resolve(input!["path"]!.GetValue<string>());
            var result = new ExpandedResult { File = path, SizeBytes = new FileInfo(path).Length, OriginalSha256 = Hash(path) };
            var owned = new List<string>();
            try
            {
                Require(result.OriginalSha256.Equals(input["sha256"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase), "Source hash changed since discovery");
                var package = Inspect(path);
                result.Version = package.Version;
                result.Independent = package;
                var project = StoryProject.Open(path);
                if (Path.GetFileName(path) == "Coronavirus Presentation - backup.story")
                {
                    var title = project.Slides.Single(value => value.PartName == "story/slides/slide.xml").Objects.Single(value => value.Id == "c91fa824-1a62-4579-8c89-6279d41985d3");
                    Require(Math.Abs(title.TextRuns.First().FontSize - 45) < 0.001, "Coronavirus title lost its inherited 45-point font size");
                    Require(title.Paragraphs.First().Alignment == "Center", "Coronavirus title lost its inherited centered paragraph alignment");
                    result.Checks.Add("Coronavirus opening title inherits its 45-point font size and centered layout alignment");
                }
                Require(project.AppVersion == package.Version, "Declared version differs from independent XML");
                Require(project.Slides.Count == package.Slides.Count, $"Slide count differs: independent={package.Slides.Count}, Core={project.Slides.Count}");
                Require(project.Scenes.Count == package.ExpectedModelScenes, $"Scene count differs: independent={package.ExpectedModelScenes}, Core={project.Scenes.Count}");
                foreach (var scene in package.SceneOrders)
                {
                    var modelScene = project.Scenes.Single(value => value.Id == scene.Id);
                    Require(modelScene.IsQuestionBank == scene.IsQuestionBank && modelScene.Slides.Select(value => value.PartName).SequenceEqual(scene.SlidePartNames), "Scene/question-bank ownership or slide order differs for " + scene.Id);
                }
                Require(project.Variables.Count == package.Variables, "Variable count differs from independent XML");
                foreach (var expected in package.Slides)
                {
                    var slide = project.Slides.Single(value => value.PartName == expected.PartName);
                    Require(slide.Id == expected.Id, "Slide identity differs for " + expected.PartName);
                    Require(slide.Layers.Count == expected.Layers.Count, "Layer count differs for " + expected.PartName);
                    VerifyObjects(expected.Objects, slide.Objects.Where(value => !value.IsInherited).ToArray(), result);
                    foreach (var layer in expected.Layers)
                        VerifyObjects(layer.Objects, slide.Layers.Single(value => value.Id == layer.Id).Objects.Where(value => !value.IsInherited).ToArray(), result);
                }
                result.Checks.Add("Independent XML scene/slide/layer/object/text counts and identities agree");
                Require(package.RelationshipProblems.Count == 0, "Source has unresolved internal package relationships: " + string.Join("; ", package.RelationshipProblems.Take(4)));

                Require(project.Media.Count == package.Media.Count, "Media inventory count differs");
                foreach (var media in package.Media)
                {
                    var exposed = project.Media.Single(value => value.PartName == media.Key);
                    Require(exposed.Size == media.Value.Size, "Media size differs for " + media.Key);
                    if (exposed.Size > 64L * 1024 * 1024) { result.MediaAboveReadLimit.Add(media.Key); continue; }
                    var bytes = project.GetMediaBytes(media.Key);
                    Require(bytes is not null && Sha(bytes) == media.Value.Sha256, "Media read differs for " + media.Key);
                    result.MediaReadAndMatched++;
                }
                foreach (var image in AllObjects(project).Where(value => value.ImagePartName is not null).Select(value => value.ImagePartName!).Distinct())
                {
                    var bytes = project.GetMediaBytes(image);
                    if (bytes is null) result.UnresolvedImageReferences.Add(image);
                    else result.ResolvedImageReferences++;
                }
                result.Checks.Add("All media within the documented 64 MB read limit accessed and hash-matched");

                var unchanged = Path.Combine(work, results.Count + "-unchanged.story"); owned.Add(unchanged);
                project.SaveCopy(unchanged);
                Require(Hash(unchanged) == result.OriginalSha256, "No-change copy differs from source bytes");
                result.Checks.Add("No-change copy byte-identical");
                var samples = SelectSamples(project);
                Require(samples.Count > 0, "No supported text run available to exercise editing");
                foreach (var sample in samples)
                {
                    var item = Find(project, sample);
                    project.UpdateTextRun(item, sample.Run, sample.Expected);
                    result.TextSamples.Add(sample);
                }
                var edited = Path.Combine(work, results.Count + "-edited.story"); owned.Add(edited);
                project.SaveCopy(edited);
                var after = Inspect(edited);
                Require(package.PartHashes.Keys.SequenceEqual(after.PartHashes.Keys), "Package entry names/order changed");
                var actualChanged = package.PartHashes.Keys.Where(key => package.PartHashes[key] != after.PartHashes[key]).Order().ToArray();
                var expectedChanged = samples.Select(value => value.PartName).Distinct().Order().ToArray();
                Require(actualChanged.SequenceEqual(expectedChanged), "Unexpected changed parts: " + string.Join(", ", actualChanged));
                Require(package.RelationshipProblems.SequenceEqual(after.RelationshipProblems), "Edit changed package reference validity");
                Require(RawPreserved(path, edited, expectedChanged.ToHashSet()), "Untouched compressed ZIP records changed beyond central offsets");
                var reopened = StoryProject.Open(edited);
                foreach (var sample in samples)
                    Require(Find(reopened, sample).TextRuns.Single(value => value.Index == sample.Run).Text == sample.Expected, "Multiline text did not survive reopening " + sample.PartName + "#" + sample.ObjectId);
                result.Checks.Add($"{samples.Count} sampled multiline run edits reopened, with unrelated decoded/raw ZIP data preserved");
                for (var index = 0; index < samples.Count; index++) project.Undo();
                var undone = Path.Combine(work, results.Count + "-undone.story"); owned.Add(undone);
                project.SaveCopy(undone);
                Require(Hash(undone) == result.OriginalSha256, "Undo did not return the exact original bytes");
                for (var index = 0; index < samples.Count; index++) project.Redo();
                var redone = Path.Combine(work, results.Count + "-redone.story"); owned.Add(redone);
                project.SaveCopy(redone);
                Require(MemberHashes(redone).SequenceEqual(after.PartHashes), "Redo did not reproduce edited contents");
                result.Checks.Add("Multiple-edit undo restored every source byte; redo restored edited members");
                result.Status = "passed";
            }
            catch (Exception error) { result.Status = "failed"; result.Error = error.GetType().Name + ": " + error.Message; }
            finally
            {
                result.SourceUnchanged = Hash(path) == result.OriginalSha256;
                if (!result.SourceUnchanged) { result.Status = "failed"; result.Error += "; SOURCE CHANGED"; }
                foreach (var file in owned) if (File.Exists(file)) File.Delete(file);
            }
            results.Add(result);
            Console.WriteLine(result.Status + ": " + Path.GetFileName(path) + (result.Error is null ? "" : " - " + result.Error));
        }
        var semantics = KnownRenderingSemantics();
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, discovery, new_projects_tested = results.Count, passed = results.Count(value => value.Status == "passed"), failures = results.Count(value => value.Status == "failed") + semantics.Count(value => value.Status == "failed"), native_storyline_reopen = "unverified; independent parser/package checks do not establish native or visual compatibility", cases = results, semantic_regressions = semantics };
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        CorpusPaths.WriteAllText(reportPath, JsonSerializer.Serialize(report, JsonOptions));
        CorpusPaths.WriteAllText(Path.ChangeExtension(reportPath, ".md"), Markdown(results, discovery) + "\n## Targeted rendering regressions\n\n" + string.Join("\n", semantics.Select(value => "- " + Path.GetFileName(value.File) + ": " + value.Status + ". " + (value.Error ?? value.Checks) + "; source unchanged=" + value.SourceUnchanged)) + "\n");
        Console.WriteLine("Results: " + reportPath);
        return results.Any(value => value.Status == "failed") || semantics.Any(value => value.Status == "failed") ? 1 : 0;
    }

    private static List<SemanticRegression> KnownRenderingSemantics()
    {
        var result = new List<SemanticRegression>();
        foreach (var path in new[] { CorpusPaths.Resolve(@"{cmm125-2017}\M1\Module 1 - CA.story"), CorpusPaths.Resolve(@"{cmm125-2017}\M1\Sample Quiz Module 1.story") })
        {
            var check = new SemanticRegression { File = path }; result.Add(check);
            if (!File.Exists(path)) { check.Status = "not-found"; continue; }
            var hash = Hash(path);
            try
            {
                var project = StoryProject.Open(path);
                if (Path.GetFileName(path).StartsWith("Module"))
                {
                    // Source slide2 layoutG matches layoutc/internalG; master3 owns layoutc and fonts/@major is Impact.
                    var title = project.Slides.Single(value => value.PartName == "story/slides/slide2.xml").Objects.Single(value => value.Id == "e2516602-7992-4dba-9e9f-cdecd48d5058");
                    Require(title.TextRuns.First().FontFamily == "Impact", "Module1 +major did not resolve to owning master3 Impact");
                    Require(title.Paragraphs.First().Alignment == "Right", "Module1 title local paragraph alignment differs");
                    check.Checks = "Owning-master +major resolves to Impact; title remains right-aligned";
                }
                else
                {
                    var slide = project.Slides.Single(value => value.PartName == "story/slides/slide.xml");
                    var picture = slide.Objects.Single(value => value.Id == "2345994f-46b0-4d44-8f79-d872cc99fcde");
                    Require(Math.Abs(picture.Width - 130) < 0.001 && Math.Abs(picture.X - 361) < 0.001 && picture.FlipX, "Quiz reversed picture bounds were not normalized to x361,width130,FlipX");
                    Require(slide.Objects.All(value => value.Kind != "g"), "Quiz group GUID references became phantom drawable objects");
                    Require(project.Scenes.Where(value => value.IsQuestionBank).Select(value => value.Slides.Count).SequenceEqual(new[] { 10, 1 }), "Quiz question-bank ownership/order was lost");
                    check.Checks = "Mirrored picture retains width130/FlipX; no phantom group GUIDs; two question banks retain10/1 slides";
                }
                check.Status = "passed";
            }
            catch (Exception error) { check.Status = "failed"; check.Error = error.Message; }
            finally { check.SourceUnchanged = Hash(path) == hash; if (!check.SourceUnchanged) { check.Status = "failed"; check.Error += "; SOURCE CHANGED"; } }
        }
        return result;
    }

    private static IReadOnlyList<StoryObject> AllObjects(StoryProject project) => project.Slides.SelectMany(value => value.Objects.Concat(value.Layers.SelectMany(layer => layer.Objects))).ToArray();
    private static StoryObject Find(StoryProject project, TextSample sample) => AllObjects(project).Single(value => value.PartName == sample.PartName && value.LayerId == sample.LayerId && value.Id == sample.ObjectId);
    private static List<TextSample> SelectSamples(StoryProject project)
    {
        var candidates = AllObjects(project).Where(value => !value.IsInherited && value.IsEditableText && value.TextRuns.Any(run => run.Text.Length > 0)).ToArray();
        var selected = candidates.GroupBy(value => value.Kind).Select(group => group.First())
            .Concat(candidates.Where(value => value.LayerId.Length > 0).Take(2))
            .Concat(candidates.Where(value => value.TextRuns.Count > 1).Take(2))
            .Concat(candidates.Reverse().Take(2)).Distinct().Take(8).ToArray();
        var result = selected.Select(value => new TextSample { PartName = value.PartName, LayerId = value.LayerId, ObjectId = value.Id, Kind = value.Kind, Run = value.TextRuns.First(run => run.Text.Length > 0).Index, Expected = value.TextRuns.First(run => run.Text.Length > 0).Text + "\nStoryCanvas expanded check <&> \u03a9\nLine two" }).ToList();
        var multiple = selected.FirstOrDefault(value => value.TextRuns.Count > 1);
        if (multiple is not null)
        {
            var last = multiple.TextRuns.Last();
            if (!result.Any(value => value.ObjectId == multiple.Id && value.PartName == multiple.PartName && value.LayerId == multiple.LayerId && value.Run == last.Index))
                result.Add(new TextSample { PartName = multiple.PartName, LayerId = multiple.LayerId, ObjectId = multiple.Id, Kind = multiple.Kind, Run = last.Index, Expected = last.Text + "\nSecond span <&> \u03a9\nFinal line" });
        }
        return result;
    }
    private static void VerifyObjects(List<ExpectedObject> expected, IReadOnlyList<StoryObject> actual, ExpandedResult result)
    {
        Require(expected.Count == actual.Count, $"Object count differs: independent={expected.Count}, Core={actual.Count}");
        for (var index = 0; index < expected.Count; index++)
        {
            var source = expected[index]; var model = source.Id.Length > 0 ? actual.Single(value => value.Id == source.Id) : actual[index];
            Require(model.Kind == source.Kind, "Object kind differs");
            Require(model.Text == source.VisibleText, "Displayed text differs for " + model.PartName + "#" + source.Id);
            Require(model.TextRuns.Select(run => run.Text).SequenceEqual(source.RunTexts), "Rich-text run discovery differs for " + model.PartName + "#" + source.Id);
            if (source.TextForm == "plain-string")
            {
                result.PlainLabelsVisible++;
                if (source.PlainMirrorAgrees) Require(model.IsEditableText, "A safely mirrored direct label was not editable");
            }
            if (source.RunTexts.Count > 0 && !model.IsEditableText) result.ReadOnlyRichTextObjects++;
            if (model.Kind is "pic" or "picture" && model.ImagePartName is null)
            {
                result.PictureObjectsWithoutResolvedAsset++;
                result.MissingPictureAssets.Add(model.PartName + "#" + model.Id + " (" + model.Name + ")");
            }
        }
    }
    private static PackageEvidence Inspect(string path)
    {
        using var zip = OpenZip(path);
        var evidence = new PackageEvidence();
        var names = zip.Entries.Select(value => value.FullName).ToHashSet(StringComparer.Ordinal);
        Require(names.Count == zip.Entries.Count, "Duplicate package members");
        foreach (var entry in zip.Entries)
        {
            using var stream = entry.Open(); var hash = Convert.ToHexString(SHA256.HashData(stream));
            evidence.PartHashes.Add(entry.FullName, hash);
            if (entry.FullName.StartsWith("story/media/") && !entry.FullName.EndsWith('/')) evidence.Media.Add(entry.FullName, new MediaEvidence(entry.Length, hash));
        }
        var app = Xml(zip.GetEntry("docProps/app.xml")!);
        evidence.Version = app.Descendants().FirstOrDefault(value => value.Name.LocalName == "AppVersion")?.Value ?? "Unknown";
        var story = Xml(zip.GetEntry("story/story.xml")!);
        var regularScenes = (Child(story.Root!, "sceneLst")?.Elements() ?? []).Where(value => value.Name.LocalName == "scene").ToArray();
        var banks = story.Descendants().Where(value => value.Name.LocalName == "scene" && value.Parent?.Name.LocalName == "bankLst").ToArray();
        var serializedScenes = regularScenes.Concat(banks).ToArray();
        evidence.SerializedScenes = regularScenes.Length;
        evidence.SerializedQuestionBanks = banks.Length;
        evidence.Variables = story.Descendants().Count(value => value.Name.LocalName == "var" && value.Parent?.Name.LocalName == "varLst");
        var rels = zip.GetEntry("story/_rels/story.xml.rels");
        var slideTargets = rels is null ? new Dictionary<string, string>() : Xml(rels).Root!.Elements().ToDictionary(value => Attr(value, "Id"), value => Resolve("story/", Attr(value, "Target")));
        var assigned = serializedScenes.SelectMany(value => value.Descendants().Where(item => item.Name.LocalName == "sldId").Select(item => slideTargets.GetValueOrDefault(item.Value))).Where(value => value is not null).ToHashSet();
        foreach (var scene in serializedScenes) evidence.SceneOrders.Add(new SceneEvidence { Id = Attr(scene, "g"), IsQuestionBank = scene.Parent?.Name.LocalName == "bankLst", SlidePartNames = scene.Descendants().Where(value => value.Name.LocalName == "sldId").Select(value => slideTargets.GetValueOrDefault(value.Value)).Where(value => value is not null && names.Contains(value)).Cast<string>().ToList() });
        foreach (var entry in zip.Entries.Where(value => value.FullName.StartsWith("story/slides/") && value.FullName.EndsWith(".xml") && !value.FullName.Contains("/_rels/")))
        {
            var document = Xml(entry); var root = document.Root!;
            var slide = new SlideEvidence { PartName = entry.FullName, Id = Attr(root, "g"), Name = Attr(root, "name"), Objects = Objects(root) };
            foreach (var layer in Child(root, "sldLayerLst")?.Elements() ?? []) slide.Layers.Add(new LayerEvidence { Id = Attr(layer, "g"), Objects = Objects(layer) });
            evidence.Slides.Add(slide);
            foreach (var group in document.Descendants().Where(value => value.Name.LocalName == "text").GroupBy(value => TextForm(value.Value))) evidence.StoredTextForms[group.Key] = evidence.StoredTextForms.GetValueOrDefault(group.Key) + group.Count();
            evidence.TriggerNodes += document.Descendants().Count(value => value.Name.LocalName == "trig");
            evidence.StateNodes += document.Descendants().Count(value => value.Name.LocalName == "state");
            evidence.AnimationNodes += document.Descendants().Count(value => value.Name.LocalName.Contains("anim", StringComparison.OrdinalIgnoreCase) || value.Name.LocalName.Contains("motionPath", StringComparison.OrdinalIgnoreCase));
        }
        evidence.ExpectedModelScenes = evidence.SerializedScenes + evidence.SerializedQuestionBanks + (evidence.Slides.Any(value => !assigned.Contains(value.PartName)) ? 1 : 0);
        evidence.ObjectKinds = evidence.Slides.SelectMany(value => value.Objects.Concat(value.Layers.SelectMany(layer => layer.Objects))).GroupBy(value => value.Kind).ToDictionary(group => group.Key, group => group.Count());
        evidence.MasterAndLayoutParts = names.Count(value => (value.StartsWith("story/slideMasters/") || value.StartsWith("story/slideLayouts/")) && value.EndsWith(".xml") && !value.Contains("/_rels/"));
        evidence.MediaExtensions = evidence.Media.Keys.GroupBy(value => Path.GetExtension(value).ToLowerInvariant()).ToDictionary(group => group.Key, group => group.Count());
        if (zip.GetEntry("docProps/featureManifest.xml") is { } manifest) evidence.DeclaredFeatures = Xml(manifest).Root!.Elements().Select(value => value.Name.LocalName).Distinct().ToList();
        foreach (var entry in zip.Entries.Where(value => value.FullName.EndsWith(".rels")))
        {
            var split = entry.FullName.LastIndexOf("/_rels/", StringComparison.Ordinal);
            var parent = split < 0 ? "" : entry.FullName[..split] + "/";
            foreach (var rel in Xml(entry).Root!.Elements())
            {
                var target = Attr(rel, "Target");
                if (Attr(rel, "TargetMode") == "External" || Uri.TryCreate(target, UriKind.Absolute, out _) && !target.StartsWith('/')) continue;
                var resolved = Resolve(parent, target);
                if (!names.Contains(resolved)) evidence.RelationshipProblems.Add(entry.FullName + "#" + Attr(rel, "Id") + " -> " + resolved);
            }
        }
        evidence.RelationshipProblems.Sort(StringComparer.Ordinal);
        return evidence;
    }
    private static List<ExpectedObject> Objects(XElement owner)
    {
        var result = new List<ExpectedObject>();
        void Visit(XElement element)
        {
            // A group's <g> children are references to siblings, never drawable objects.
            if (element.Name.LocalName == "g") return;
            if (element.Name.LocalName == "group") { foreach (var item in (Child(element, "childLst") ?? Child(element, "shapeLst"))?.Elements() ?? []) Visit(item); return; }
            var text = Child(element, "text")?.Value ?? ""; var runs = new List<string>();
            if (TextForm(text) == "rich-xml") runs = ReadXml(text).Descendants().Where(value => value.Name.LocalName == "Span").Select(value => Attr(value, "Text")).ToList();
            if (TextForm(text) == "plain-string") runs.Add(text);
            result.Add(new ExpectedObject { Id = Attr(element, "g"), Kind = element.Name.LocalName, TextForm = TextForm(text), RunTexts = runs, VisibleText = Child(element, "plain")?.Value ?? (runs.Count > 0 ? string.Concat(runs) : text), PlainMirrorAgrees = Child(element, "plain") is null || Child(element, "plain")!.Value == text });
        }
        foreach (var element in (Child(owner, "shapeLst")?.Elements() ?? []).OrderBy(value => double.TryParse(Attr(value, "zOrder"), out var number) ? number : 0)) Visit(element);
        return result;
    }
    private static string TextForm(string text) { if (string.IsNullOrWhiteSpace(text)) return "empty"; try { _ = ReadXml(text); return "rich-xml"; } catch (XmlException) { return text.TrimStart().StartsWith('<') ? "unparsed-markup" : "plain-string"; } }
    private static XDocument Xml(ZipArchiveEntry entry) { using var stream = entry.Open(); using var reader = XmlReader.Create(stream, Settings()); return XDocument.Load(reader, LoadOptions.PreserveWhitespace); }
    private static XDocument ReadXml(string xml) { using var reader = XmlReader.Create(new StringReader(xml), Settings()); return XDocument.Load(reader, LoadOptions.PreserveWhitespace); }
    private static XmlReaderSettings Settings() => new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 64 * 1024 * 1024 };
    private static XElement? Child(XElement value, string name) => value.Elements().FirstOrDefault(item => item.Name.LocalName == name);
    private static string Attr(XElement value, string name) => value.Attribute(name)?.Value ?? "";
    private static string Resolve(string parent, string target) => Uri.UnescapeDataString(new Uri(new Uri("https://storycanvas.invalid/" + parent), target).AbsolutePath).TrimStart('/');
    private static ZipArchive OpenZip(string path) => new(File.OpenRead(path), ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: ZipEncoding);
    private static Dictionary<string, string> MemberHashes(string path) { using var zip = OpenZip(path); return zip.Entries.ToDictionary(value => value.FullName, value => { using var stream = value.Open(); return Convert.ToHexString(SHA256.HashData(stream)); }); }
    private static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    // Hash raw local ranges without loading large courses into memory. Central offsets alone may differ.
    private static bool RawPreserved(string before, string after, HashSet<string> changed)
    {
        var left = RawHashes(before); var right = RawHashes(after);
        return left.Keys.SequenceEqual(right.Keys) && left.Where(value => !changed.Contains(value.Key)).All(value => right[value.Key] == value.Value);
    }
    private static Dictionary<string, string> RawHashes(string path)
    {
        using var stream = File.OpenRead(path);
        var tail = new byte[(int)Math.Min(65557, stream.Length)]; stream.Position = stream.Length - tail.Length; stream.ReadExactly(tail);
        var end = -1;
        for (var index = tail.Length - 22; index >= 0; index--) if (U32(tail, index) == 0x06054b50 && index + 22 + U16(tail, index + 20) == tail.Length) { end = index; break; }
        Require(end >= 0, "ZIP end record missing");
        var count = U16(tail, end + 10); var centralOffset = U32(tail, end + 16); stream.Position = centralOffset;
        var records = new List<(string Name, long Offset, byte[] Header)>();
        for (var index = 0; index < count; index++)
        {
            var header = new byte[46]; stream.ReadExactly(header); Require(U32(header, 0) == 0x02014b50, "ZIP central record invalid");
            var extra = new byte[U16(header, 28) + U16(header, 30) + U16(header, 32)]; stream.ReadExactly(extra);
            var encoding = (U16(header, 8) & 0x800) != 0 ? Encoding.UTF8 : ZipEncoding;
            var name = encoding.GetString(extra, 0, U16(header, 28)); var offset = U32(header, 42); header.AsSpan(42, 4).Clear();
            records.Add((name, offset, [.. header, .. extra]));
        }
        var offsets = records.Select(value => value.Offset).Append(centralOffset).Order().ToArray();
        var result = new Dictionary<string, string>(); var buffer = new byte[1024 * 1024];
        foreach (var record in records)
        {
            var length = offsets[Array.IndexOf(offsets, record.Offset) + 1] - record.Offset; stream.Position = record.Offset;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); hash.AppendData(record.Header);
            while (length > 0) { var read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, length)); Require(read > 0, "Truncated raw member"); hash.AppendData(buffer, 0, read); length -= read; }
            result.Add(record.Name, Convert.ToHexString(hash.GetHashAndReset()));
        }
        return result;
    }
    private static ushort U16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));
    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
    private static string Markdown(List<ExpandedResult> cases, JsonNode discovery)
    {
        var output = new StringBuilder("# Expanded Storyline project checks\n\n");
        output.AppendLine($"Scanned only `{{articulate-projects}}` and `{{cmm125}}`: {discovery["files"]} files, {discovery["previously_tested_files"]} previously tested hashes, {cases.Count} new unique projects. Inputs were read-only; generated copies were removed after checking.\n");
        output.AppendLine("| New project | Declared version | Slides / scenes | Layers | Matched media | Multiline edits | Result |\n| --- | --- | ---: | ---: | ---: | ---: | --- |");
        foreach (var item in cases) output.AppendLine($"| {Path.GetFileName(item.File)} | {item.Version} | {item.Independent?.Slides.Count} / {item.Independent?.SerializedScenes} | {item.Independent?.Slides.Sum(value => value.Layers.Count)} | {item.MediaReadAndMatched} | {item.TextSamples.Count} | {item.Status} |");
        foreach (var item in cases)
        {
            output.AppendLine("\n## " + Path.GetFileName(item.File) + "\n");
            output.AppendLine($"Source: `{item.File}`. {item.SizeBytes:N0} bytes. SHA-256 `{item.OriginalSha256}`. Original unchanged: **{item.SourceUnchanged}**.\n");
            if (item.Error is not null) output.AppendLine("Failure: " + item.Error + "\n");
            foreach (var check in item.Checks) output.AppendLine("- " + check);
            output.AppendLine($"\nText sample kinds: {string.Join(", ", item.TextSamples.Select(value => value.Kind).Distinct())}. Plain labels checked: {item.PlainLabelsVisible}; read-only rich text objects: {item.ReadOnlyRichTextObjects}. Resolved image references: {item.ResolvedImageReferences}; unresolved: {item.UnresolvedImageReferences.Count}; picture objects with no exposed image asset: {item.PictureObjectsWithoutResolvedAsset}.");
            foreach (var missing in item.MissingPictureAssets) output.AppendLine("\nKnown image discovery gap: `" + missing + "`.");
            foreach (var unresolved in item.UnresolvedImageReferences) output.AppendLine("\nKnown unresolved image asset: `" + unresolved + "`.");
            if (item.Independent is { } source) output.AppendLine($"\nStored features requiring visual/playback verification: {source.Slides.Sum(value => value.Layers.Count)} layers, {source.StateNodes} state nodes, {source.TriggerNodes} triggers, {source.AnimationNodes} animation-related XML nodes, {source.MasterAndLayoutParts} master/layout parts. Media types: {string.Join(", ", source.MediaExtensions.Select(value => value.Key + " (" + value.Value + ")"))}. Declared features: {string.Join(", ", source.DeclaredFeatures)}.");
        }
        output.AppendLine("\nThese checks establish independent package/model agreement and sampled edit preservation. **Native Storyline reopening, visual fidelity, animation, interaction playback, quiz scoring and LMS publishing remain unverified.** Stored states, layers, masters/layouts and audio/video can exceed the current approximate canvas renderer. See the JSON report for per-project source structure, text forms and exact edited object/run identities.");
        return output.ToString();
    }
}

sealed class ExpandedResult
{
    public string File { get; set; } = "";
    public long SizeBytes { get; set; }
    public string OriginalSha256 { get; set; } = "";
    public string Version { get; set; } = "";
    public string Status { get; set; } = "not-run";
    public string? Error { get; set; }
    public bool SourceUnchanged { get; set; }
    public List<string> Checks { get; } = [];
    public PackageEvidence? Independent { get; set; }
    public List<TextSample> TextSamples { get; } = [];
    public int MediaReadAndMatched { get; set; }
    public List<string> MediaAboveReadLimit { get; } = [];
    public int ResolvedImageReferences { get; set; }
    public List<string> UnresolvedImageReferences { get; } = [];
    public int PictureObjectsWithoutResolvedAsset { get; set; }
    public List<string> MissingPictureAssets { get; } = [];
    public int PlainLabelsVisible { get; set; }
    public int ReadOnlyRichTextObjects { get; set; }
}
sealed class PackageEvidence
{
    public string Version { get; set; } = "";
    public int SerializedScenes { get; set; }
    public int SerializedQuestionBanks { get; set; }
    public int ExpectedModelScenes { get; set; }
    public List<SceneEvidence> SceneOrders { get; } = [];
    public int Variables { get; set; }
    public List<SlideEvidence> Slides { get; } = [];
    public Dictionary<string, int> ObjectKinds { get; set; } = [];
    public Dictionary<string, int> StoredTextForms { get; } = [];
    public Dictionary<string, MediaEvidence> Media { get; } = [];
    public Dictionary<string, string> PartHashes { get; } = [];
    public Dictionary<string, int> MediaExtensions { get; set; } = [];
    public List<string> RelationshipProblems { get; } = [];
    public List<string> DeclaredFeatures { get; set; } = [];
    public int TriggerNodes { get; set; }
    public int StateNodes { get; set; }
    public int AnimationNodes { get; set; }
    public int MasterAndLayoutParts { get; set; }
}
sealed class SlideEvidence { public string PartName { get; set; } = ""; public string Id { get; set; } = ""; public string Name { get; set; } = ""; public List<ExpectedObject> Objects { get; set; } = []; public List<LayerEvidence> Layers { get; } = []; }
sealed class SceneEvidence { public string Id { get; set; } = ""; public bool IsQuestionBank { get; set; } public List<string> SlidePartNames { get; set; } = []; }
sealed class LayerEvidence { public string Id { get; set; } = ""; public List<ExpectedObject> Objects { get; set; } = []; }
sealed class ExpectedObject { public string Id { get; set; } = ""; public string Kind { get; set; } = ""; public string TextForm { get; set; } = ""; public bool PlainMirrorAgrees { get; set; } [JsonIgnore] public string VisibleText { get; set; } = ""; [JsonIgnore] public List<string> RunTexts { get; set; } = []; public int RunCount => RunTexts.Count; }
sealed record MediaEvidence(long Size, string Sha256);
sealed class TextSample { public string PartName { get; set; } = ""; public string LayerId { get; set; } = ""; public string ObjectId { get; set; } = ""; public string Kind { get; set; } = ""; public int Run { get; set; } [JsonIgnore] public string Expected { get; set; } = ""; public string ExpectedSha256 => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Expected))); }
sealed class SemanticRegression { public string File { get; set; } = ""; public string Status { get; set; } = "not-run"; public string Checks { get; set; } = ""; public string? Error { get; set; } public bool SourceUnchanged { get; set; } }
