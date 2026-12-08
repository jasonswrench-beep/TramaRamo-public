using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    static StoryProject() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    private static Encoding LegacyZipEncoding => Encoding.GetEncoding(437);
    private const long MaxXmlBytes = 64 * 1024 * 1024;
    // Security review T-L2: while a project opens, the XML parts it parses share one 256 MiB budget (the largest corpus
    // course has 16.45 MB of XML), and no object list may hold more than 20,000 shapes (the corpus maximum is 90).
    private const long MaxOpeningXmlBytes = 256L * 1024 * 1024;
    private const int MaxShapesPerList = 20000;
    private long _openingXmlBytes;
    private readonly Dictionary<string, PartDocument> _parts = new(StringComparer.Ordinal);
    private readonly Guid _identity = Guid.NewGuid();
    private readonly Dictionary<Slot, string> _edits = [];
    private ProjectSnapshot _savedSnapshot = ProjectSnapshot.Empty();
    private readonly Stack<ProjectSnapshot> _undo = [];
    private readonly Stack<ProjectSnapshot> _redo = [];
    private readonly Dictionary<string, long> _entrySizes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _relationships = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _assetChecksums = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _resolvedAssets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]?> _thumbnails = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _mediaGate = new();
    private readonly Dictionary<string, StorySlide> _slideCache = new(StringComparer.Ordinal);
    private readonly List<string> _warnings = [];
    private ZipArchive? _openingArchive;
    private byte[] _sourceHash = [];
    private bool _imageIndexBuilt;
    private PartDocument _story = null!;
    private PartDocument? _summary;

    public string FilePath { get; private init; } = "";
    public string Title => Path.GetFileNameWithoutExtension(FilePath);
    public string AppVersion { get; private set; } = "Unknown";
    public double CanvasWidth { get; private set; } = 720;
    public double CanvasHeight { get; private set; } = 540;

    /// <summary>
    /// Ratio between the size Storyline 360 shows in its Font Size box and the stored rich-text FontSize.
    /// Measured in Storyline 3.130 (storyline-roundtrip/r82acc, 2026-12-07, defect D5): the box shows FontSize ×
    /// max(1, min(width / 720, height / 540)) of the slide size, the scale at which a 720×540 slide fits, never below 1,
    /// whatever <c>UseNewFontScaling</c> says. So 1280×720 shows × 4/3 (Storyline stores a typed 24 as 18), 1000×750
    /// × 750/540, and 720×540, 960×540, 540×720 and 720×405 unchanged. Text runs report the shown size.
    /// </summary>
    public double FontScale { get; private set; } = 1;

    internal static double ComputeFontScale(double canvasWidth, double canvasHeight) =>
        double.IsFinite(canvasWidth) && double.IsFinite(canvasHeight) && canvasWidth > 0 && canvasHeight > 0
            ? Math.Max(1, Math.Min(canvasWidth / 720, canvasHeight / 540)) : 1;

    /// <summary>Converts a size shown in Storyline's Font Size box to this project's stored FontSize.</summary>
    internal double ToStoredFontSize(double shown) => Math.Round(shown / FontScale, 6);
    public bool IsDirty => !EqualSnapshots(CaptureSnapshot(), _savedSnapshot);
    public int PendingChanges => _edits.Count + _partOverrides.Count + _removedParts.Count;
    public int EntryCount => _entrySizes.Count;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public IReadOnlyList<StoryScene> Scenes { get; private set; } = [];
    public IReadOnlyList<StorySlide> Slides { get; private set; } = [];
    public IReadOnlyList<StoryVariable> Variables { get; private set; } = [];
    public IReadOnlyList<StoryMedia> Media { get; private set; } = [];
    public IReadOnlyList<string> Warnings => _warnings;

    private StoryProject() { }

    public static StoryProject Open(string path)
    {
        path = Path.GetFullPath(path);
        if (!File.Exists(path)) throw new FileNotFoundException("The project file does not exist.", path);
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> magic = stackalloc byte[8];
        if (source.Read(magic) < 4) throw new InvalidDataException("The project is empty or incomplete.");
        if (magic[0] == 0xD0 && magic[1] == 0xCF && magic[2] == 0x11 && magic[3] == 0xE0)
            throw new NotSupportedException("This is a legacy binary Storyline project. TramaRamo opens ZIP/XML Storyline 2 and 360 projects. Its original file has not been changed. A legacy importer is planned.");
        if (magic[0] != 'P' || magic[1] != 'K') throw new InvalidDataException("This file is not a supported Storyline ZIP/XML project.");
        source.Position = 0;
        var project = new StoryProject { FilePath = path, _sourceHash = SHA256.HashData(source) };
        source.Position = 0;
        using var archive = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true, entryNameEncoding: LegacyZipEncoding);
        if (archive.Entries.Count > 30000) throw new InvalidDataException("The project has too many package members for this version.");
        long total = 0;
        foreach (var entry in archive.Entries)
        {
            if (!project._entrySizes.TryAdd(entry.FullName, entry.Length)) throw new InvalidDataException("Duplicate ZIP member names make this project ambiguous.");
            total = checked(total + entry.Length);
            if (entry.FullName.StartsWith('/') || entry.FullName.Contains('\\') || entry.FullName.Split('/').Contains("..")) throw new InvalidDataException("The project contains an unsafe package path.");
        }
        if (total > 4L * 1024 * 1024 * 1024) throw new NotSupportedException("This project exceeds the 4 GB expanded-size limit for this version.");
        if (!project._entrySizes.ContainsKey("story/story.xml")) throw new InvalidDataException("The package does not contain story/story.xml.");
        foreach (var entry in project._entrySizes) project._sourceEntrySizes.Add(entry.Key, entry.Value);
        project._openingArchive = archive;
        project._story = project.GetPart("story/story.xml");
        if (project._entrySizes.ContainsKey("docProps/app.xml"))
            project.AppVersion = project.GetPart("docProps/app.xml").Original.Document.Descendants().FirstOrDefault(e => e.Name.LocalName == "AppVersion")?.Value ?? "Unknown";
        if (project._entrySizes.ContainsKey("docProps/summary.xml")) project._summary = project.GetPart("docProps/summary.xml");
        var size = Child(project._story.Original.Document.Root, "propLst")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "sz" && Number(e, "w", 0) > 0 && Number(e, "h", 0) > 0) ?? project._story.Original.Document.Descendants().FirstOrDefault(e => e.Name.LocalName == "sz" && Number(e, "w", 0) > 0 && Number(e, "h", 0) > 0);
        if (size != null)
        {
            project.CanvasWidth = Number(size, "w", 720);
            project.CanvasHeight = Number(size, "h", 540);
        }
        project.FontScale = ComputeFontScale(project.CanvasWidth, project.CanvasHeight);
        foreach (var media in project._story.Original.Document.Descendants().Where(e => e.Name.LocalName == "media"))
        {
            var checksum = media.Descendants().FirstOrDefault(e => e.Name.LocalName == "md5Checksum")?.Elements().FirstOrDefault(e => e.Name.LocalName == "stream")?.Value;
            var id = A(media, "g");
            project.RegisterAssetResource(id);
            if (id.Length > 0 && checksum?.Length == 32) project._assetChecksums[id] = checksum;
        }
        project.Media = project._entrySizes.Where(e => e.Key.StartsWith("story/media/", StringComparison.Ordinal) && !e.Key.EndsWith('/')).Select(e => new StoryMedia(e.Key, Path.GetFileName(e.Key), e.Value)).ToList();
        project.LoadRenderTemplates();
        project.RebuildModels();
        project._openingArchive = null;
        project._warnings.Add("Slide rendering is approximate. Supported master/layout graphics, colors, text styles and image posters are shown; animations, complex effects and interaction playback are not executed.");
        project._warnings.Add("Save Copy preserves unknown parts. Reopening edited files in native Storyline remains a required compatibility check; it has not been certified.");
        if (project._entrySizes.ContainsKey("docProps/featureManifest.xml"))
        {
            var features = project.GetPart("docProps/featureManifest.xml").Original.Document.Root?.Elements().Select(e => e.Name.LocalName).Distinct().ToList() ?? [];
            if (features.Count > 0) project._warnings.Add("Declared project features preserved: " + string.Join(", ", features));
        }
        return project;
    }

    private void RebuildModels()
    {
        var root = _story.Current(_edits).Root!;
        Variables = Child(root, "varLst")?.Elements().Where(e => e.Name.LocalName == "var").Select(e => new StoryVariable(A(e, "name"), A(e, "dataType"), A(e, "val"), A(e, "type"))).ToList() ?? [];
        var scenes = new List<StoryScene>();
        var slides = new List<StorySlide>();
        var partNames = new HashSet<string>(StringComparer.Ordinal);
        var rels = Relationships("story/story.xml");
        var index = 0;
        var regularScenes = Child(root, "sceneLst")?.Elements().Where(e => e.Name.LocalName == "scene") ?? [];
        var questionBanks = root.Descendants().Where(e => e.Name.LocalName == "bankLst").SelectMany(e => e.Elements().Where(s => s.Name.LocalName == "scene"));
        foreach (var scene in regularScenes.Concat(questionBanks))
        {
            var isBank = scene.Parent?.Name.LocalName == "bankLst";
            var sceneName = A(scene, "name");
            if (string.IsNullOrWhiteSpace(sceneName)) sceneName = isBank ? A(scene, "desc", "Default question bank") : "Scene " + (scenes.Count + 1);
            if (isBank) sceneName = "Question bank: " + sceneName;
            var model = new StoryScene { Id = A(scene, "g"), Name = sceneName, IsQuestionBank = isBank, ProjectIdentity = _identity };
            var sceneSlides = new List<StorySlide>();
            foreach (var reference in Child(scene, "sldIdLst")?.Elements() ?? [])
            {
                if (!rels.TryGetValue(reference.Value.Trim(), out var name) || !_entrySizes.ContainsKey(name)) continue;
                if (!partNames.Add(name)) continue;
                sceneSlides.Add(ParseSlide(name, sceneName, ++index));
            }
            model.Slides = sceneSlides;
            scenes.Add(model);
            slides.AddRange(sceneSlides);
        }
        var unassigned = new List<StorySlide>();
        foreach (var name in _entrySizes.Keys.Where(n => n.StartsWith("story/slides/", StringComparison.Ordinal) && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !n.Contains("/_rels/")))
            if (partNames.Add(name)) unassigned.Add(ParseSlide(name, "Unassigned slides", ++index));
        if (unassigned.Count > 0)
        {
            scenes.Add(new StoryScene { Id = "unassigned", Name = "Unassigned slides", Slides = unassigned });
            slides.AddRange(unassigned);
        }
        if (slides.Count == 0) throw new InvalidDataException("No readable slide parts were found in the project.");
        Scenes = scenes;
        Slides = slides;
    }

    private StorySlide ParseSlide(string partName, string sceneName, int index)
    {
        if (_slideCache.TryGetValue(partName, out var cached))
        {
            cached.Index = index;
            cached.SceneName = sceneName;
            cached.IsChanged = IsPartChanged(partName);
            return cached;
        }
        var part = GetPart(partName);
        var root = part.Current(_edits).Root!;
        var id = A(root, "g");
        var name = A(root, "name");
        var context = ContextFor(root, partName);
        var layers = new List<StoryLayer>();
        foreach (var layer in Child(root, "sldLayerLst")?.Elements().Where(e => e.Name.LocalName is "sldLayer" or "feedBackLayer") ?? [])
        {
            var layerId = A(layer, "g");
            var layerName = A(layer, "name");
            if (string.IsNullOrWhiteSpace(layerName)) layerName = A(layer, "defaultName");
            if (string.IsNullOrWhiteSpace(layerName)) layerName = "Layer " + (layers.Count + 1);
            var layerContext = A(layer, "layoutG").Length > 0 ? ContextFor(layer, partName) : context;
            layers.Add(new StoryLayer { Id = layerId, Name = layerName, Objects = Objects(part, layer, layerId, layerContext), Triggers = Triggers(layer), InheritedObjects = layerContext.Layout != null ? InheritedObjects(layerContext.Layout, layerContext) : [], BackgroundColor = FillColor(Child(layer, "bg"), layerContext) });
            ApplyLayerAppearance(layers[^1], layer);
            layers[^1].Groups = ReadGroups(part, layer, layerId, layers[^1].Objects);
        }
        var objects = Objects(part, root, "", context);
        if (string.IsNullOrWhiteSpace(name)) name = objects.FirstOrDefault(o => o.Name.Contains("title", StringComparison.OrdinalIgnoreCase) && o.Text.Length > 0)?.Text.Replace('\r', ' ').Replace('\n', ' ').Trim() ?? "Slide " + index;
        if (name.Length > 120) name = name[..117] + "...";
        var slide = new StorySlide { Id = id, PartName = partName, Name = name, SceneName = sceneName, Index = index, Notes = Child(root, "note")?.Value ?? Child(root, "notes")?.Value ?? "", IsHiddenFromMenu = A(root, "hideToc") == "true", IsIncludedInSlideCount = A(root, "includeInSlideCounts") == "true", IsIncludedInReview = A(root, "showInReview") == "true", UsesNextSlideTransition = A(root, "useNextTrans") == "true", AdvancesAutomatically = A(root, "advMode") == "auto", Objects = objects, Layers = layers, Triggers = Triggers(root), IsChanged = IsPartChanged(partName), ProjectIdentity = _identity, ElementIndex = part.CurrentIndex(root) };
        ApplySlideAppearance(slide, root, context);
        slide.Groups = ReadGroups(part, root, "", objects);
        _slideCache[partName] = slide;
        return slide;
    }

    private IReadOnlyList<StoryObject> Objects(PartDocument part, XElement owner, string layerId, RenderContext context, bool inherited = false)
    {
        var objects = new List<StoryObject>();
        var shapes = Child(owner, "shapeLst");
        if (shapes == null) return objects;
        if (shapes.Elements().Take(MaxShapesPerList + 1).Count() > MaxShapesPerList)
            throw new InvalidDataException("An object list holds more than 20,000 shapes, which this version does not open.");
        // Security review T-L2: children by parentG once, instead of rescanning the whole list for every group.
        var byParent = shapes.Elements().Where(e => A(e, "parentG").Length > 0).ToLookup(e => A(e, "parentG"), StringComparer.Ordinal);
        var orderRoots = shapes.Elements().Where(e => A(e, "parentG").Length == 0).ToArray();
        var canReorderContainer = orderRoots.All(e => A(e, "g").Length > 0 && double.IsFinite(Number(e, "zOrder", double.NaN)))
            && orderRoots.Select(e => A(e, "g")).Distinct(StringComparer.OrdinalIgnoreCase).Count() == orderRoots.Length;
        var siblings = shapes.Elements().Where(e => A(e, "g").Length > 0).GroupBy(e => A(e, "g")).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        // A child reference without matching parent ownership is not a proven
        // top-level stacking boundary. Preserve such containers until their
        // composite/group transforms and ownership can be edited together.
        canReorderContainer &= shapes.Elements().SelectMany(parent => (Child(parent, "childLst")?.Elements().Where(e => e.Name.LocalName == "g") ?? [])
            .Select(reference => (Parent: A(parent, "g"), Child: reference.Value.Trim())))
            .All(link => siblings.TryGetValue(link.Child, out var child) && A(child, "parentG").Equals(link.Parent, StringComparison.OrdinalIgnoreCase));
        var emitted = new HashSet<XElement>();
        // Security review T-M1: group children are followed with an explicit stack in the same depth-first order the
        // recursive walk used, and a chain of groups deeper than 32 levels refuses the part instead of overflowing the stack.
        void Add(XElement start, string startParent = "", bool startGrouped = false)
        {
            var pending = new Stack<(XElement Element, string Parent, bool Grouped, int Depth)>();
            pending.Push((start, startParent, startGrouped, 0));
            while (pending.Count > 0)
            {
                var (element, parentName, grouped, depth) = pending.Pop();
                if (!emitted.Add(element) || element.Name.LocalName == "g") continue;
                if (element.Name.LocalName != "group") { Emit(element, parentName, grouped); continue; }
                if (depth >= 32) throw new InvalidDataException("This course nests groups more than 32 levels deep, which is not supported.");
                var prefix = parentName + A(element, "name") + " / ";
                var next = new List<XElement>();
                foreach (var child in Child(element, "childLst")?.Elements() ?? Child(element, "shapeLst")?.Elements() ?? [])
                {
                    if (child.Name.LocalName != "g") next.Add(child);
                    else if (siblings.TryGetValue(child.Value.Trim(), out var referenced)) next.Add(referenced);
                }
                next.AddRange(byParent[A(element, "g")].OrderBy(e => Number(e, "zOrder", 0)));
                for (var i = next.Count - 1; i >= 0; i--) pending.Push((next[i], prefix, true, depth + 1));
            }
        }
        void Emit(XElement element, string parentName, bool grouped)
        {
            var kind = element.Name.LocalName;
            var location = Child(element, "loc");
            var left = Number(location, "l", 0);
            var top = Number(location, "t", 0);
            var right = Number(location, "r", left + 150);
            var bottom = Number(location, "b", top + 50);
            var timing = Child(element, "tmCtxLst")?.Elements().FirstOrDefault();
            var name = parentName + A(element, "name");
            if (string.IsNullOrWhiteSpace(name)) name = kind + " " + (objects.Count + 1);
            var model = new StoryObject {
                Id = A(element, "g", part.Name + ":" + part.CurrentIndex(element)), PartName = part.Name,
                LayerId = layerId, ElementIndex = part.CurrentIndex(element), Name = name, Kind = kind, ProjectIdentity = _identity,
                X = Math.Min(left, right), Y = Math.Min(top, bottom), Width = Math.Max(1, Math.Abs(right - left)), Height = Math.Max(1, Math.Abs(bottom - top)),
                FlipX = right < left, FlipY = bottom < top, IsInherited = inherited,
                CanEditBounds = !inherited && !grouped && A(element, "parentG").Length == 0 && new[] { "l", "t", "r", "b" }.All(k => double.IsFinite(Number(location, k, double.NaN))),
                CanReorder = canReorderContainer && !inherited && !grouped && A(element, "parentG").Length == 0,
                ZOrder = Number(element, "zOrder", 0),
                StartMs = Number(timing, "start", 0), DurationMs = Number(timing, "dur", Number(Child(element, "tmProps"), "min", 5000)),
                StateNames = Child(element, "stateLst")?.Elements().Select(e => A(e, "name", A(e, "stateName", "State"))).ToList() ?? []
            };
            PopulateObjectAppearance(model, element, context);
            if (inherited) ScaleInherited(model, element);
            objects.Add(model);
        }
        foreach (var element in shapes.Elements().Where(e => A(e, "parentG").Length == 0).OrderBy(e => Number(e, "zOrder", 0))) Add(element);
        // Keep orphaned imported shapes visible, while never emitting GUID reference nodes.
        foreach (var element in shapes.Elements().OrderBy(e => Number(e, "zOrder", 0))) Add(element, "", A(element, "parentG").Length > 0);
        return objects;
    }

    private static IReadOnlyList<StoryTrigger> Triggers(XElement owner) => owner.Descendants().Where(e => e.Name.LocalName == "trig").Select(e =>
    {
        var data = Child(e, "data");
        var action = A(data, "action");
        var ev = A(data, "event");
        return new StoryTrigger(A(e, "name", "Trigger"), ev, action, action + " · " + ev);
    }).ToList();

    public void UpdateTextRun(StoryObject item, int runIndex, string text)
    {
        ValidateText(text);
        var (part, owner, source) = EditableTextSource(item);
        var patches = BuildTextPatches(part, source, text, runIndex);
        AddStateTextMirrors(part, owner, source, patches);
        ApplyEdit(patches);
    }

    private static bool TryPlainReplacement(string plain, IReadOnlyList<string> texts, int index, string replacement, out string result)
    {
        var normalized = new StringBuilder();
        var offsets = new List<int>();
        for (var i = 0; i < plain.Length; i++)
        {
            offsets.Add(i);
            if (plain[i] == '\r')
            {
                if (i + 1 < plain.Length && plain[i + 1] == '\n') i++;
                normalized.Append('\n');
            }
            else normalized.Append(plain[i]);
        }
        offsets.Add(plain.Length);
        var normalizedPlain = normalized.ToString();
        static string Normalize(string value) => value.Replace("\r\n", "\n").Replace('\r', '\n');
        var cursor = 0;
        var targetStart = -1;
        var targetLength = 0;
        for (var i = 0; i < texts.Count; i++)
        {
            var value = Normalize(texts[i]);
            var found = value.Length == 0 ? cursor : normalizedPlain.IndexOf(value, cursor, StringComparison.Ordinal);
            if (found < 0) { result = plain; return false; }
            if (i == index) { targetStart = offsets[found]; targetLength = offsets[found + value.Length] - targetStart; }
            cursor = found + value.Length;
        }
        var newText = plain.Contains("\r\n", StringComparison.Ordinal) ? Normalize(replacement).Replace("\n", "\r\n") : Normalize(replacement);
        result = targetStart < 0 ? plain : plain.Remove(targetStart, targetLength).Insert(targetStart, newText);
        return true;
    }

    public void RenameSlide(StorySlide slide, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 250) throw new ArgumentException("Enter a slide name from 1 to 250 characters.");
        XmlConvert.VerifyXmlChars(name);
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity) throw new InvalidOperationException("This slide does not belong to the open project.");
        slide = Slides.SingleOrDefault(s => s.PartName == slide.PartName && s.Id == slide.Id)
            ?? throw new InvalidOperationException("This slide is no longer available.");
        var part = GetOwnedPart(slide.PartName);
        var current = part.CurrentElements(_edits)[slide.ElementIndex];
        if (A(current, "name") == name) return;
        var original = part.Original.Elements[slide.ElementIndex];
        var patches = new List<(PartDocument Part, TextPatch Patch)> { (part, part.Original.Attribute(original, "name", name)) };
        if (_summary != null)
            foreach (var e in _summary.Original.Elements.Where(e => e.Name.LocalName == "slide" && A(e, "g") == slide.Id && e.Attribute("name") != null))
                patches.Add((_summary, _summary.Original.Attribute(e, "name", name)));
        ApplyEdit(patches);
    }

    public void UpdateBounds(StoryObject item, double x, double y, double width, double height)
    {
        ApplyEdit(BoundsPatches(ResolveSelection([item])[0], x, y, width, height));
    }

    private List<(PartDocument Part, TextPatch Patch)> BoundsPatches(StoryObject item, double x, double y, double width, double height)
    {
        if (item.ProjectIdentity != _identity) throw new InvalidOperationException("This object does not belong to the open project.");
        if (!item.CanEditBounds) throw new NotSupportedException("Inherited or grouped geometry is read-only. Its original content is preserved.");
        if (!item.CanResizeBounds && (Math.Abs(width - item.Width) > .00000001 || Math.Abs(height - item.Height) > .00000001))
            throw new NotSupportedException("This object's states require coordinated resizing. You can move it; its size is preserved in this build.");
        if (new[] { x, y, width, height }.Any(v => !double.IsFinite(v) || Math.Abs(v) > 100000) || width <= 0 || height <= 0) throw new ArgumentException("Geometry values must be finite; width and height must be positive.");
        var part = GetOwnedPart(item.PartName);
        var element = part.CurrentElements(_edits)[item.ElementIndex];
        var location = Child(element, "loc") ?? throw new NotSupportedException("This object's geometry is not supported yet.");
        if (new[] { "l", "t", "r", "b" }.Any(key => !double.IsFinite(Number(location, key, double.NaN))))
            throw new NotSupportedException("This object's geometry is incomplete and is preserved read-only.");
        var original = part.Original.Elements[part.CurrentIndex(location)];
        var values = new Dictionary<string, double> { ["l"] = item.FlipX ? x + width : x, ["t"] = item.FlipY ? y + height : y, ["r"] = item.FlipX ? x : x + width, ["b"] = item.FlipY ? y : y + height };
        var patches = values.Where(v => Math.Abs(Number(location, v.Key, double.NaN) - v.Value) > 0.00000001).Select(v => (part, part.Original.Attribute(original, v.Key, v.Value.ToString("0.########", CultureInfo.InvariantCulture)))).ToList();
        AddGeometryFlags(part, element,
            Math.Abs(x - Math.Min(Number(location, "l", 0), Number(location, "r", 0))) > .00000001 || Math.Abs(y - Math.Min(Number(location, "t", 0), Number(location, "b", 0))) > .00000001,
            Math.Abs(width - Math.Abs(Number(location, "r", 0) - Number(location, "l", 0))) > .00000001 || Math.Abs(height - Math.Abs(Number(location, "b", 0) - Number(location, "t", 0))) > .00000001, patches);
        return patches;
    }

    private void ApplyEdit(IEnumerable<(PartDocument Part, TextPatch Patch)> mutations)
    {
        var next = new Dictionary<Slot, string>(_edits);
        foreach (var (part, patch) in mutations)
        {
            var slot = new Slot(part.Name, patch.Start, patch.Length);
            var original = part.Original.Text.Substring(patch.Start, patch.Length);
            if (patch.Replacement == original) next.Remove(slot);
            else next[slot] = patch.Replacement;
        }
        if (EqualEdits(next, _edits)) return;
        // Validate before committing the transaction, including edits to summary caches.
        foreach (var partName in next.Keys.Select(k => k.Part).Distinct())
            _ = LexicalXml.Parse(GetPart(partName).PatchedText(next));
        var before = CaptureSnapshot();
        try { ReplaceEdits(next); }
        catch { RestoreSnapshot(before); throw; }
        _undo.Push(before);
        _redo.Clear();
    }
    public void Undo()
    {
        if (!CanUndo) return;
        var current = CaptureSnapshot();
        RestoreSnapshot(_undo.Peek());
        _undo.Pop(); _redo.Push(current);
    }
    public void Redo()
    {
        if (!CanRedo) return;
        var current = CaptureSnapshot();
        RestoreSnapshot(_redo.Peek());
        _redo.Pop(); _undo.Push(current);
    }
    private void ReplaceEdits(Dictionary<Slot, string> edits)
    {
        var changed = _edits.Keys.Concat(edits.Keys).Distinct().Where(k => _edits.GetValueOrDefault(k) != edits.GetValueOrDefault(k)).Select(k => k.Part).Distinct().ToArray();
        foreach (var name in changed)
        {
            if (_parts.TryGetValue(name, out var part)) part.Invalidate();
            _slideCache.Remove(name);
        }
        _edits.Clear();
        foreach (var e in edits) _edits.Add(e.Key, e.Value);
        RebuildModels();
    }
    private static bool EqualEdits(Dictionary<Slot, string> a, Dictionary<Slot, string> b) => a.Count == b.Count && a.All(e => b.TryGetValue(e.Key, out var value) && value == e.Value);

    public void SaveCopy(string destination, bool overwrite = false)
    {
        destination = Path.GetFullPath(destination);
        if (destination.Equals(FilePath, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Choose a new filename. Save Copy never overwrites the opened source project.");
        using (var original = File.OpenRead(FilePath))
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(original), _sourceHash)) throw new IOException("The source project changed outside TramaRamo. Open it again before saving a copy.");
        var replacements = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var partName in _edits.Keys.Select(e => e.Part).Distinct())
        {
            var part = GetPart(partName);
            var text = part.PatchedText(_edits);
            _ = LexicalXml.Parse(text);
            replacements[partName] = part.Encode(text);
        }
        foreach (var pair in _partOverrides)
            if (!replacements.ContainsKey(pair.Key)) replacements.Add(pair.Key, pair.Value);
        var additions = replacements.Where(p => !_sourceEntrySizes.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        foreach (var name in additions.Keys) replacements.Remove(name);
        PreservingZip.WriteCopy(FilePath, destination, replacements, additions, _removedParts, overwrite);
        _savedSnapshot = CaptureSnapshot();
    }

    public byte[]? GetSlideThumbnail(StorySlide slide)
    {
        if (_thumbnails.TryGetValue(slide.Id, out var cached)) return cached;
        var e = _summary?.Original.Elements.FirstOrDefault(e => e.Name.LocalName == "slide" && A(e, "g") == slide.Id);
        var raw = A(e, "thumbnail");
        byte[]? result = null;
        if (raw.Length > 0 && raw.Length < 8 * 1024 * 1024)
            try { result = Convert.FromBase64String(raw); } catch (FormatException) { }
        _thumbnails[slide.Id] = result;
        return result;
    }

    public byte[]? GetMediaBytes(string partName)
    {
        lock (_mediaGate) return GetMediaBytesCore(partName);
    }
    /// <summary>The package part a media reference names: an "asset:" reference becomes its story/media file, so callers
    /// that judge a picture by its file name see the real one. Null when the reference does not resolve.</summary>
    public string? MediaPartName(string partName)
    {
        lock (_mediaGate) return ResolveMediaPartName(partName);
    }
    private byte[]? GetMediaBytesCore(string partName)
    {
        var resolved = ResolveMediaPartName(partName);
        if (resolved == null) return null;
        partName = resolved;
        if (!_entrySizes.TryGetValue(partName, out var size) || size > 64 * 1024 * 1024) return null;
        return ReadBytes(partName, 64 * 1024 * 1024);
    }
    // Share exactly the image identity resolution used by rendering with usage navigation.
    private string? ResolveMediaPartName(string partName)
    {
        if (partName.StartsWith("asset:", StringComparison.Ordinal))
        {
            var asset = partName[6..];
            lock (_mediaGate)
            {
                if (!_assetChecksums.ContainsKey(asset))
                {
                    var named = NamedImageResource(asset);
                    if (named == null) return null;
                    partName = named;
                }
                else
                {
                    if (!_imageIndexBuilt) BuildImageIndex();
                    if (!_resolvedAssets.TryGetValue(asset, out var resolved) || resolved == null) return null;
                    partName = resolved;
                }
            }
        }
        return partName;
    }
    private void BuildImageIndex()
    {
        var wanted = _assetChecksums.Values.ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipArchive(File.OpenRead(FilePath), ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: LegacyZipEncoding);
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var matchingParts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var media in Media.Where(m => IsImage(m.PartName) && m.Size <= 64 * 1024 * 1024))
        {
            string hash;
            if (_partOverrides.TryGetValue(media.PartName, out var bytes)) hash = Convert.ToHexString(MD5.HashData(bytes));
            else
            {
                using var stream = (zip.GetEntry(media.PartName) ?? throw new IOException("The source project changed while open.")).Open();
                hash = Convert.ToHexString(MD5.HashData(stream));
            }
            if (wanted.Contains(hash))
            {
                hashes.TryAdd(hash, media.PartName);
                matchingParts.Add(media.PartName, hash);
            }
        }
        foreach (var pair in _assetChecksums)
        {
            var named = NamedImageResource(pair.Key);
            _resolvedAssets[pair.Key] = named != null && matchingParts.TryGetValue(named, out var hash)
                && hash.Equals(pair.Value, StringComparison.OrdinalIgnoreCase) ? named : hashes.GetValueOrDefault(pair.Value);
        }
        _imageIndexBuilt = true;
    }
    private static bool IsImage(string path) => new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".emf", ".wmf" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, string> Relationships(string partName)
    {
        if (_relationships.TryGetValue(partName, out var existing)) return existing;
        var slash = partName.LastIndexOf('/');
        var folder = slash < 0 ? "" : partName[..(slash + 1)];
        var leaf = partName[(slash + 1)..];
        var relName = folder + "_rels/" + leaf + ".rels";
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (_entrySizes.ContainsKey(relName))
        {
            var root = GetPart(relName).Current(_edits).Root!;
            foreach (var relationship in root.Elements())
            {
                if (A(relationship, "TargetMode").Equals("External", StringComparison.OrdinalIgnoreCase)) continue;
                var target = A(relationship, "Target");
                if (Uri.TryCreate(target, UriKind.Absolute, out var absolute) && !target.StartsWith('/')) continue;
                var path = target.StartsWith('/') ? target[1..] : folder + target;
                var segments = new List<string>();
                foreach (var segment in Uri.UnescapeDataString(path).Split('/'))
                {
                    if (segment is "." or "") continue;
                    if (segment == "..") { if (segments.Count == 0) throw new InvalidDataException("Relationship escapes the package root."); segments.RemoveAt(segments.Count - 1); }
                    else segments.Add(segment);
                }
                result[A(relationship, "Id")] = string.Join('/', segments);
            }
        }
        _relationships[partName] = result;
        return result;
    }
    private PartDocument GetOwnedPart(string name)
    {
        if (!_parts.TryGetValue(name, out var part)) throw new InvalidOperationException("This object does not belong to the open project.");
        return part;
    }
    private PartDocument GetPart(string name)
    {
        if (_parts.TryGetValue(name, out var existing)) return existing;
        PartDocument part;
        if (!_partOverrides.ContainsKey(name) && _sourceParts.TryGetValue(name, out var original)) part = original;
        else
        {
            var bytes = ReadBytes(name, MaxXmlBytes);
            if (_openingArchive != null && (_openingXmlBytes += bytes.Length) > MaxOpeningXmlBytes)
                throw new NotSupportedException("This project has more than 256 MB of XML, which this version does not open.");
            part = new PartDocument(name, bytes);
            if (!_partOverrides.ContainsKey(name)) _sourceParts.Add(name, part);
        }
        _parts.Add(name, part);
        return part;
    }
    private byte[] ReadBytes(string name, long limit)
    {
        if (!_entrySizes.TryGetValue(name, out var size)) throw new InvalidDataException("Missing project part: " + name);
        if (size > limit) throw new NotSupportedException("The project part exceeds the supported size: " + name);
        if (_partOverrides.TryGetValue(name, out var bytes)) return bytes.ToArray();
        if (_openingArchive != null) return ReadEntry(_openingArchive.GetEntry(name)!);
        using var zip = new ZipArchive(File.OpenRead(FilePath), ZipArchiveMode.Read, leaveOpen: false, entryNameEncoding: LegacyZipEncoding);
        return ReadEntry(zip.GetEntry(name) ?? throw new InvalidDataException("The source project changed while open."));
    }
    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var data = new MemoryStream();
        stream.CopyTo(data);
        if (data.Length != entry.Length) throw new InvalidDataException("Incomplete compressed project part.");
        return data.ToArray();
    }
    private string CurrentContent(PartDocument part, XElement original)
    {
        var span = part.Original.Spans[part.Original.Index(original)];
        if (_edits.TryGetValue(new Slot(part.Name, span.StartEnd, span.ContentEnd - span.StartEnd), out var value)) return System.Net.WebUtility.HtmlDecode(value);
        return part.Original.RawContent(original);
    }
    private static XElement? Child(XElement? e, string name) => e?.Elements().FirstOrDefault(x => x.Name.LocalName == name);
    private static string A(XElement? e, string name, string fallback = "") => e?.Attribute(name)?.Value ?? fallback;
    private static double Number(XElement? e, string name, double fallback) => double.TryParse(A(e, name), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : fallback;

    private sealed class PartDocument
    {
        public string Name { get; }
        public LexicalXml Original { get; }
        private readonly Encoding _encoding;
        private readonly byte[] _bom;
        private XDocument? _current;
        private XElement[]? _elements;
        private Dictionary<XElement, int>? _index;
        public PartDocument(string name, byte[] bytes)
        {
            Name = name;
            _bom = bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? [0xEF, 0xBB, 0xBF] : bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }) ? [0xFF, 0xFE] : bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }) ? [0xFE, 0xFF] : [];
            _encoding = _bom.SequenceEqual(new byte[] { 0xFF, 0xFE }) ? new UnicodeEncoding(false, false, true) : _bom.SequenceEqual(new byte[] { 0xFE, 0xFF }) ? new UnicodeEncoding(true, false, true) : new UTF8Encoding(false, true);
            var text = _encoding.GetString(bytes, _bom.Length, bytes.Length - _bom.Length);
            Original = new LexicalXml(text);
        }
        public string PatchedText(Dictionary<Slot, string> edits) => LexicalXml.Apply(Original.Text, edits.Where(e => e.Key.Part == Name).Select(e => new TextPatch(e.Key.Start, e.Key.Length, e.Value)));
        public XDocument Current(Dictionary<Slot, string> edits)
        {
            if (_current != null) return _current;
            _current = edits.Keys.Any(e => e.Part == Name) ? LexicalXml.Parse(PatchedText(edits)) : Original.Document;
            _elements = _current.Root!.DescendantsAndSelf().ToArray();
            if (_elements.Length != Original.Elements.Length) throw new InvalidDataException("An edit unexpectedly changed the authoring XML structure.");
            _index = _elements.Select((e, i) => (e, i)).ToDictionary(e => e.e, e => e.i);
            return _current;
        }
        public XElement[] CurrentElements(Dictionary<Slot, string> edits) { Current(edits); return _elements!; }
        public int CurrentIndex(XElement e) => _index![e];
        public void Invalidate() { _current = null; _elements = null; _index = null; }
        public byte[] Encode(string text) => [.. _bom, .. _encoding.GetBytes(text)];
    }
}
