using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StorySlideDuplicateOptions
{
    public string? Name { get; init; }
    /// <summary>Zero-based destination index. -1 inserts after the source in its scene, or appends elsewhere.</summary>
    public int Index { get; init; } = -1;
}

public sealed partial class StoryProject
{
    private sealed record CourseCatalog(PartDocument RelsPart, LexicalXml Rels, PartDocument TypesPart, LexicalXml Types);
    private sealed record CourseSlideClone(StorySlide Slide, LexicalXml Xml, XAttribute[] Identities, string? RelsPart);
    private sealed record CourseRemoval(Dictionary<string, byte[]> Replacements, HashSet<string> Removals);

    private CourseCatalog StructureCatalog()
    {
        var rp = GetPart("story/_rels/story.xml.rels"); var rels = StructuralXmlFor(rp);
        if (rels.Document.Root!.Name != XName.Get("Relationships", PackageRelationshipsNamespace))
            throw new NotSupportedException("The project's relationship catalog is not mapped for slide duplication/deletion.");
        var links = rels.Document.Root.Elements().ToArray();
        if (links.Any(e => e.Name != XName.Get("Relationship", PackageRelationshipsNamespace) || A(e, "Id").Length == 0
            || A(e, "Type").Length == 0 || A(e, "Target").Length == 0 || A(e, "TargetMode") is not ("" or "Internal" or "External"))
            || links.Select(e => A(e, "Id")).Distinct(StringComparer.Ordinal).Count() != links.Length)
            throw new NotSupportedException("Repair ambiguous or incomplete project relationships first.");
        if (links.Where(e => A(e, "TargetMode") != "External").Any(e => !_entrySizes.ContainsKey(RelationshipTarget("story/story.xml", A(e, "Target")))))
            throw new NotSupportedException("Repair missing project parts first.");
        if (!_entrySizes.ContainsKey(ContentTypesPart)) throw new NotSupportedException("A mapped content-type catalog is required.");
        var tp = GetPart(ContentTypesPart); var types = StructuralXmlFor(tp);
        if (types.Document.Root!.Name != XName.Get("Types", PackageContentTypesNamespace)) throw new NotSupportedException("The content-type catalog is not mapped.");
        var defaults = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var overrides = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in types.Document.Root.Elements())
        {
            if (e.Name.Namespace != PackageContentTypesNamespace || A(e, "ContentType").Length == 0) throw new NotSupportedException("The content-type catalog contains unmapped declarations.");
            if (e.Name.LocalName == "Default")
            {
                if (A(e, "Extension").Length == 0 || !defaults.Add(A(e, "Extension"))) throw new NotSupportedException("Content-type defaults must be unique.");
            }
            else if (e.Name.LocalName == "Override")
            {
                var target = Uri.UnescapeDataString(A(e, "PartName").TrimStart('/'));
                if (!_entrySizes.ContainsKey(target) || !overrides.Add(target)) throw new NotSupportedException("Content-type overrides must have unique existing targets.");
            }
            else throw new NotSupportedException("The content-type catalog contains unmapped declarations.");
        }
        foreach (var name in _entrySizes.Keys.Where(n => n != ContentTypesPart && !n.EndsWith('/')))
            if (!overrides.Contains(name) && !defaults.Contains(Path.GetExtension(name).TrimStart('.')))
                throw new NotSupportedException("The content-type catalog must describe every existing part.");
        return new(rp, rels, tp, types);
    }

    private CourseSlideClone PrepareSlideClone(CourseGraph graph, StorySlide slide)
    {
        var owned = OwnedCourseSlide(graph, slide); var current = Slides.Single(s => s.PartName == owned.Part);
        var xml = StructuralXmlFor(GetPart(owned.Part)); var root = xml.Document.Root!;
        if (root.Name != graph.List.Name.Namespace + "sld" || A(root, "layoutType") is not ("" or "Content")
            || current.Layers.Count > 0 || current.Triggers.Count > 0 || current.Groups.Count > 0
            || root.Descendants().Any(e => e.Name.LocalName is "sldLayerLst" or "trigLst" && e.HasElements)
            || root.Elements().Count(e => e.Name.LocalName == "shapeLst") != 1)
            throw new NotSupportedException("Duplicate supports independent content slides. Layers, triggers, questions and groups need their own duplication contract.");
        var shapes = Child(root, "shapeLst")!.Elements().ToArray();
        if (shapes.Length != current.Objects.Count) throw new NotSupportedException("The slide contains unmapped object declarations.");
        if (current.Objects.Count > 0) _ = ResolveStructuralObjects(current.Objects);
        var owners = new HashSet<XElement>(shapes) { root };
        foreach (var owner in shapes.Append(root)) foreach (var e in owner.Descendants().Where(e => IsOwnedTiming(e, owner))) owners.Add(e);
        var identities = root.DescendantsAndSelf().Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName is "g" or "verG" && a.Value.Length > 0 && !IsEmptySourceId(a.Value)).ToArray();
        if (identities.Any(a => a.Name.Namespace != XNamespace.None || !owners.Contains(a.Parent!) || !Guid.TryParseExact(a.Value, "D", out _))
            || identities.Select(a => a.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count() != identities.Length
            || !identities.Any(a => ReferenceEquals(a.Parent, root) && a.Name.LocalName == "g"))
            throw new NotSupportedException("The slide contains ambiguous or unmapped source identities.");
        var keys = identities.Select(a => a.Value).ToArray();
        foreach (var a in root.DescendantsAndSelf().Attributes().Where(a => !a.IsNamespaceDeclaration))
        {
            if (!keys.Any(id => ContainsSourceReference(a.Value, id))) continue;
            if (!keys.Contains(a.Value, StringComparer.OrdinalIgnoreCase) || a.Name.LocalName is "name" or "typeName" or "assetG" or "layoutG" or "masterG" or "styleG" or "fontG")
                throw new NotSupportedException("An embedded or shared-resource reference cannot be remapped for slide duplication.");
        }
        if (root.DescendantNodes().OfType<XText>().Any(t => keys.Any(id => ContainsSourceReference(t.Value, id))))
            throw new NotSupportedException("Embedded text references owned identities and cannot be remapped for slide duplication.");
        var relName = SlideRelationshipPart(owned.Part);
        if (_entrySizes.ContainsKey(relName))
        {
            var rr = GetPart(relName).Current(_edits).Root!; var links = rr.Elements().ToArray();
            if (rr.Name != XName.Get("Relationships", PackageRelationshipsNamespace)
                || links.Any(e => e.Name != XName.Get("Relationship", PackageRelationshipsNamespace) || A(e, "Type") != "media" || A(e, "Id").Length == 0
                    || A(e, "TargetMode") is not ("" or "Internal") || !RelationshipTarget(owned.Part, A(e, "Target")).StartsWith("story/media/", StringComparison.Ordinal)
                    || !_entrySizes.ContainsKey(RelationshipTarget(owned.Part, A(e, "Target"))))
                || links.Select(e => A(e, "Id")).Distinct(StringComparer.Ordinal).Count() != links.Length)
                throw new NotSupportedException("Only existing internal media relationships can be shared by a duplicate slide.");
            if (links.Any(e => keys.Any(id => e.Attributes().Any(a => ContainsSourceReference(a.Value, id)))))
                throw new NotSupportedException("A slide relationship refers to an owned identity.");
        }
        else relName = null;
        return new(current, xml, identities, relName);
    }

    private static string SlideRelationshipPart(string slidePart) => slidePart[..(slidePart.LastIndexOf('/') + 1)] + "_rels/" + Path.GetFileName(slidePart) + ".rels";
    private static string CopyCourseName(string name) => (name.Length > 250 ? name[..250] : name) + " copy";
    private static bool CourseCapability(Action prepare)
    {
        try { prepare(); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException or System.Xml.XmlException) { return false; }
    }
    public bool CanDuplicateSlide(StorySlide? slide) => slide != null && CourseCapability(() => { _ = StructureCatalog(); _ = PrepareSlideClone(ReadCourseGraph(), slide); });
    public bool CanDuplicateScene(StoryScene? scene) => scene != null && CourseCapability(() =>
    {
        _ = StructureCatalog(); var graph = ReadCourseGraph(); var owner = OwnedCourseScene(graph, scene); EnsureCourseEntryIsMapped(owner);
        foreach (var slide in Scenes.Single(s => s.Id == scene.Id).Slides) _ = PrepareSlideClone(graph, slide);
        _ = SceneCloneFragment(graph, owner, Guid.NewGuid().ToString(), CourseSceneName(CopyCourseName(scene.Name)));
    });

    public StorySlide DuplicateSlide(StorySlide slide, StoryScene? destination = null, StorySlideDuplicateOptions? options = null)
    {
        options ??= new(); var catalog = StructureCatalog(); var graph = ReadCourseGraph(); var source = PrepareSlideClone(graph, slide);
        var sourceOwner = OwnedCourseSlide(graph, slide);
        destination ??= Scenes.Single(s => s.Id == A(sourceOwner.Scene, "g"));
        var target = OwnedCourseScene(graph, destination); EnsureCourseEntryIsMapped(target);
        var list = Child(target, "sldIdLst")!; var refs = list.Elements().ToArray();
        var index = options.Index == -1 ? ReferenceEquals(target, sourceOwner.Scene) ? Array.IndexOf(refs, sourceOwner.Reference) + 1 : refs.Length : options.Index;
        if (index < 0 || index > refs.Length) throw new ArgumentOutOfRangeException(nameof(options.Index));
        var name = SlideCreationName(options.Name ?? CopyCourseName(source.Slide.Name));
        var reserved = _entrySizes.Keys.Where(IsXmlPart).SelectMany(n => GetPart(n).Current(_edits).Descendants().Attributes()).Select(a => a.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewId() { string id; do { id = Guid.NewGuid().ToString(); } while (!reserved.Add(id)); return id; }
        var map = source.Identities.ToDictionary(a => a.Value, _ => NewId(), StringComparer.OrdinalIgnoreCase);
        var clonePatches = source.Xml.Document.Root!.DescendantsAndSelf().Attributes().Where(a => !a.IsNamespaceDeclaration && map.ContainsKey(a.Value))
            .Select(a => source.Xml.Attribute(a, map[a.Value])).ToList();
        clonePatches.Add(source.Xml.Attribute(source.Xml.Document.Root, "name", name));
        string partName; do { partName = "story/slides/storycanvas-" + Guid.NewGuid().ToString("N") + ".xml"; }
        while (_entrySizes.Keys.Contains(partName, StringComparer.OrdinalIgnoreCase) || _entrySizes.Keys.Contains(SlideRelationshipPart(partName), StringComparer.OrdinalIgnoreCase));
        var relIds = catalog.Rels.Document.Root!.Elements().Select(e => A(e, "Id")).ToHashSet(StringComparer.Ordinal);
        string relId; do { relId = "R" + Guid.NewGuid().ToString("N"); } while (!relIds.Add(relId));
        var reference = new XElement(list.Name.Namespace + "sldId", relId).ToString(SaveOptions.DisableFormatting);
        var insert = index == refs.Length ? graph.Xml.AppendChild(list, reference) : new TextPatch(graph.Xml.Spans[graph.Xml.Index(refs[index])].Start, 0, reference);
        var link = new XElement(XName.Get("Relationship", PackageRelationshipsNamespace), new XAttribute("Id", relId), new XAttribute("Type", "slide"), new XAttribute("Target", partName[6..]));
        var additions = new Dictionary<string, byte[]> { [partName] = GetPart(source.Slide.PartName).Encode(LexicalXml.Apply(source.Xml.Text, clonePatches)) };
        if (source.RelsPart != null) additions[SlideRelationshipPart(partName)] = GetPackagePartBytes(source.RelsPart);
        var typeFragments = additions.Keys.Select(n => new XElement(XName.Get("Override", PackageContentTypesNamespace), new XAttribute("PartName", "/" + n),
            new XAttribute("ContentType", n == partName ? "application/slide+xml" : "application/vnd.openxmlformats-package.relationships+xml")).ToString(SaveOptions.DisableFormatting));
        var replacements = new Dictionary<string, byte[]>
        {
            [graph.Part.Name] = graph.Part.Encode(LexicalXml.Apply(graph.Xml.Text, [insert])),
            [catalog.RelsPart.Name] = catalog.RelsPart.Encode(LexicalXml.Apply(catalog.Rels.Text, [catalog.Rels.AppendChild(catalog.Rels.Document.Root, link.ToString(SaveOptions.DisableFormatting))])),
            [ContentTypesPart] = catalog.TypesPart.Encode(LexicalXml.Apply(catalog.Types.Text, [catalog.Types.AppendChild(catalog.Types.Document.Root!, string.Concat(typeFragments))]))
        };
        StorySlide? result = null;
        RunTransaction(() => { ApplyPackageChanges(replacements, additions, []); result = Slides.Single(s => s.PartName == partName && s.Id == map[source.Slide.Id]); });
        return result!;
    }

    private static string SceneCloneFragment(CourseGraph graph, XElement owner, string id, string name)
    {
        var owned = new[] { A(owner, "g"), A(owner, "verG") }.Where(s => s.Length > 0 && !IsEmptySourceId(s)).ToArray();
        if (owner.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name.Namespace != XNamespace.None && a.Name.LocalName is "g" or "verG")
            || owner.Elements().Any(e => e.Name.LocalName != "sldIdLst")
            || owner.Attributes().Where(a => a.Name.LocalName is not ("g" or "verG")).Any(a => owned.Any(k => ContainsSourceReference(a.Value, k))))
            throw new NotSupportedException("The scene contains unmapped identity or entry metadata.");
        var node = new XElement(owner); node.SetAttributeValue("g", id); node.SetAttributeValue("verG", Guid.NewGuid()); node.SetAttributeValue("name", name);
        node.Elements().Single().RemoveNodes(); return node.ToString(SaveOptions.DisableFormatting);
    }

    public StoryScene DuplicateScene(StoryScene scene, string? name = null)
    {
        _ = StructureCatalog(); var graph = ReadCourseGraph(); var owner = OwnedCourseScene(graph, scene); EnsureCourseEntryIsMapped(owner);
        var slides = Scenes.Single(s => s.Id == scene.Id).Slides.ToArray();
        foreach (var s in slides) _ = PrepareSlideClone(graph, s);
        var id = Guid.NewGuid().ToString(); var fragment = SceneCloneFragment(graph, owner, id, CourseSceneName(name ?? CopyCourseName(scene.Name)));
        StoryScene? result = null;
        RunTransaction(() =>
        {
            var span = graph.Xml.Spans[graph.Xml.Index(owner)]; CommitCourse(graph, [new TextPatch(span.End, 0, fragment)]);
            foreach (var s in slides) DuplicateSlide(s, Scenes.Single(x => x.Id == id), new() { Name = s.Name });
            result = Scenes.Single(s => s.Id == id);
        });
        return result!;
    }

    private CourseRemoval PrepareCourseRemoval(StorySlide? slide, StoryScene? scene)
    {
        var catalog = StructureCatalog(); var graph = ReadCourseGraph(); XElement owner; XElement? removedScene = null;
        (XElement Scene, XElement Reference, string Part)[] sources;
        if (scene != null)
        {
            owner = OwnedCourseScene(graph, scene); EnsureCourseEntryIsMapped(owner); removedScene = owner;
            if (graph.Scenes.Length <= 1) throw new NotSupportedException("Keep at least one regular scene.");
            var start = graph.Scenes.FirstOrDefault(s => A(s, "g").Equals(A(graph.Xml.Document.Root, "pG"), StringComparison.OrdinalIgnoreCase)) ?? graph.Scenes.First();
            if (ReferenceEquals(start, owner)) throw new NotSupportedException("Choose another starting scene before deleting this scene.");
            sources = graph.References.Values.Where(r => ReferenceEquals(r.Scene, owner)).ToArray();
        }
        else
        {
            var source = OwnedCourseSlide(graph, slide ?? throw new ArgumentNullException(nameof(slide))); owner = source.Scene;
            EnsureCourseSourceRemainsUsable(graph, owner); sources = [source];
        }
        var removals = sources.Select(s => s.Part).ToHashSet(StringComparer.Ordinal);
        foreach (var source in sources) if (_entrySizes.ContainsKey(SlideRelationshipPart(source.Part))) removals.Add(SlideRelationshipPart(source.Part));
        var ids = sources.SelectMany(s => GetPart(s.Part).Current(_edits).Descendants().Attributes()).Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName is "g" or "verG")
            .Select(a => a.Value).Concat(removedScene == null ? [] : removedScene.Attributes().Where(a => a.Name.LocalName is "g" or "verG").Select(a => a.Value))
            .Where(s => s.Length > 0 && !IsEmptySourceId(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var storyPatches = removedScene != null ? new[] { graph.Xml.RemoveElement(removedScene) } : sources.Select(s => graph.Xml.RemoveElement(s.Reference)).ToArray();
        var links = catalog.Rels.Document.Root!.Elements().Where(e => A(e, "TargetMode") != "External" && removals.Contains(RelationshipTarget(graph.Part.Name, A(e, "Target")))).ToArray();
        var typeEntries = catalog.Types.Document.Root!.Elements().Where(e => e.Name.LocalName == "Override" && removals.Contains(Uri.UnescapeDataString(A(e, "PartName").TrimStart('/')))).ToArray();
        var replacements = new Dictionary<string, byte[]>
        {
            [graph.Part.Name] = graph.Part.Encode(LexicalXml.Apply(graph.Xml.Text, storyPatches)),
            [catalog.RelsPart.Name] = catalog.RelsPart.Encode(LexicalXml.Apply(catalog.Rels.Text, links.Select(catalog.Rels.RemoveElement))),
            [ContentTypesPart] = catalog.TypesPart.Encode(LexicalXml.Apply(catalog.Types.Text, typeEntries.Select(catalog.Types.RemoveElement)))
        };
        foreach (var part in _entrySizes.Keys.Where(n => IsXmlPart(n) && !removals.Contains(n)).ToArray())
        {
            var doc = replacements.TryGetValue(part, out var bytes) ? new PartDocument(part, bytes).Current(new Dictionary<Slot, string>()) : GetPart(part).Current(_edits);
            if (doc.Descendants().Attributes().Where(a => !a.IsNamespaceDeclaration).Any(a => ids.Any(id => ContainsSourceReference(a.Value, id)))
                || doc.DescendantNodes().OfType<XText>().Any(t => ids.Any(id => ContainsSourceReference(t.Value, id))))
                throw new NotSupportedException("This content is still referenced elsewhere in the project. Update its routes or references before deleting it.");
            if (part.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                foreach (var rel in doc.Root!.Elements().Where(e => e.Name.LocalName == "Relationship" && A(e, "TargetMode") != "External"))
                    if (removals.Contains(RelationshipTarget(RelationshipOwner(part), A(rel, "Target"))))
                        throw new NotSupportedException("Another package relationship still owns this content.");
        }
        return new(replacements, removals);
    }

    public bool CanDeleteSlide(StorySlide? slide) => slide != null && CourseCapability(() => _ = PrepareCourseRemoval(slide, null));
    public bool CanDeleteScene(StoryScene? scene) => scene != null && CourseCapability(() => _ = PrepareCourseRemoval(null, scene));
    public void DeleteSlide(StorySlide slide) { var plan = PrepareCourseRemoval(slide, null); ApplyPackageChanges(plan.Replacements, new Dictionary<string, byte[]>(), plan.Removals); }
    /// <summary>Removes a nonstarting regular scene and its slides together, retaining shared media and layouts.</summary>
    public void DeleteScene(StoryScene scene) { var plan = PrepareCourseRemoval(null, scene); ApplyPackageChanges(plan.Replacements, new Dictionary<string, byte[]>(), plan.Removals); }
}
