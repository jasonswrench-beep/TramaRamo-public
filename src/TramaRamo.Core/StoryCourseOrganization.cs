using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private sealed record CourseGraph(PartDocument Part, LexicalXml Xml, XElement List, XElement[] Scenes,
        Dictionary<string, (XElement Scene, XElement Reference, string Part)> References);

    // Only regular source scenes and singly owned slide relationships may be organized.
    // Question banks and the loader's synthetic unassigned scene are never destinations.
    private CourseGraph ReadCourseGraph()
    {
        var part = GetPart("story/story.xml"); var xml = StructuralXmlFor(part); var root = xml.Document.Root!;
        var lists = root.Elements().Where(e => e.Name.LocalName == "sceneLst").ToArray();
        if (lists.Length != 1) throw new NotSupportedException("The project has no unique source scene list.");
        var list = lists[0]; var scenes = list.Elements().Where(e => e.Name.LocalName == "scene").ToArray();
        var all = scenes.Concat(root.Descendants().Where(e => e.Parent?.Name.LocalName == "bankLst" && e.Name.LocalName == "scene")).ToArray();
        if (all.Any(e => A(e, "g").Length == 0) || all.Select(e => A(e, "g")).Distinct(StringComparer.OrdinalIgnoreCase).Count() != all.Length)
            throw new NotSupportedException("The project has ambiguous scene identities.");
        var relPart = GetPart("story/_rels/story.xml.rels"); var rels = relPart.Current(_edits).Root!.Elements().Where(e => e.Name.LocalName == "Relationship").ToArray();
        if (rels.Any(e => A(e, "Id").Length == 0) || rels.Select(e => A(e, "Id")).Distinct(StringComparer.Ordinal).Count() != rels.Length)
            throw new NotSupportedException("The project has ambiguous slide relationship identities.");
        var byId = rels.ToDictionary(e => A(e, "Id"), StringComparer.Ordinal);
        var references = new Dictionary<string, (XElement, XElement, string)>(StringComparer.Ordinal);
        var parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var scene in all)
        {
            var slideLists = scene.Elements().Where(e => e.Name.LocalName == "sldIdLst").ToArray();
            if (slideLists.Length != 1) throw new NotSupportedException("Every source scene needs one mapped slide list.");
            foreach (var reference in slideLists[0].Elements())
            {
                var id = reference.Value.Trim();
                if (reference.Name.LocalName != "sldId" || reference.HasElements || reference.Attributes().Any(a => !a.IsNamespaceDeclaration)
                    || !byId.TryGetValue(id, out var rel) || A(rel, "Type") != "slide" || A(rel, "TargetMode") is not ("" or "Internal"))
                    throw new NotSupportedException("A scene contains an unmapped slide reference.");
                var target = RelationshipTarget(part.Name, A(rel, "Target"));
                if (!target.StartsWith("story/slides/", StringComparison.Ordinal) || !target.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    || target.Contains("/_rels/", StringComparison.Ordinal) || !_entrySizes.ContainsKey(target)
                    || !references.TryAdd(id, (scene, reference, target)) || !parts.Add(target))
                    throw new NotSupportedException("Slide source ownership is missing or ambiguous.");
            }
        }
        var slideIds = references.Values.Select(r => Slides.SingleOrDefault(s => s.PartName == r.Item3)?.Id).ToArray();
        if (slideIds.Any(string.IsNullOrEmpty) || slideIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != slideIds.Length)
            throw new NotSupportedException("The source slide identities are missing or ambiguous.");
        return new(part, xml, list, scenes, references);
    }

    private XElement OwnedCourseScene(CourseGraph graph, StoryScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.ProjectIdentity != _identity || scene.IsQuestionBank)
            throw new InvalidOperationException("Choose a regular source scene in this open project.");
        return graph.Scenes.SingleOrDefault(e => A(e, "g") == scene.Id)
            ?? throw new InvalidOperationException("The scene is no longer available.");
    }

    private (XElement Scene, XElement Reference, string Part) OwnedCourseSlide(CourseGraph graph, StorySlide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (slide.ProjectIdentity != _identity || !Slides.Any(s => s.PartName == slide.PartName && s.Id == slide.Id))
            throw new InvalidOperationException("The slide is not available in this open project.");
        var owners = graph.References.Values.Where(r => r.Part == slide.PartName && graph.Scenes.Contains(r.Scene)).ToArray();
        return owners.Length == 1 ? owners[0] : throw new NotSupportedException("Choose a slide owned by one regular source scene.");
    }

    public bool CanOrganizeScene(StoryScene? scene)
    {
        if (scene == null) return false;
        try { _ = OwnedCourseScene(ReadCourseGraph(), scene); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException or System.Xml.XmlException) { return false; }
    }

    public bool CanOrganizeSlide(StorySlide? slide)
    {
        if (slide == null) return false;
        try { _ = OwnedCourseSlide(ReadCourseGraph(), slide); return true; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException or IOException or System.Xml.XmlException) { return false; }
    }

    private static string CourseSceneName(string name)
    {
        ArgumentNullException.ThrowIfNull(name); name = name.Trim();
        if (name.Length is < 1 or > 255 || name.Any(char.IsControl)) throw new ArgumentException("Enter a scene name of 1 to 255 characters without control characters.");
        System.Xml.XmlConvert.VerifyXmlChars(name); return name;
    }

    private void CommitCourse(CourseGraph graph, IEnumerable<TextPatch> patches)
    {
        var result = LexicalXml.Apply(graph.Xml.Text, patches);
        ApplyPackageChanges(new Dictionary<string, byte[]> { [graph.Part.Name] = graph.Part.Encode(result) }, new Dictionary<string, byte[]>(), []);
    }

    public void RenameScene(StoryScene scene, string name)
    {
        name = CourseSceneName(name); var graph = ReadCourseGraph(); var owner = OwnedCourseScene(graph, scene);
        if (A(owner, "name") == name) return;
        CommitCourse(graph, [graph.Xml.Attribute(owner, "name", name)]);
    }

    /// <summary>Changes only the existing explicit starting-scene field.</summary>
    public void SetStartingScene(StoryScene scene)
    {
        var graph = ReadCourseGraph(); var owner = OwnedCourseScene(graph, scene);
        if (!Child(owner, "sldIdLst")!.Elements().Any()) throw new NotSupportedException("The starting scene must contain a slide.");
        var root = graph.Xml.Document.Root!;
        if (A(root, "pG").Equals(scene.Id, StringComparison.OrdinalIgnoreCase)) return;
        CommitCourse(graph, [graph.Xml.Attribute(root, "pG", scene.Id)]);
    }

    // Replace element slots with their exact source fragments. Inter-element comments,
    // whitespace, unknown list children and surrounding XML keep their original bytes.
    private static IEnumerable<TextPatch> CourseOrderPatches(LexicalXml xml, XElement[] original, XElement[] ordered)
    {
        for (var i = 0; i < original.Length; i++)
        {
            if (ReferenceEquals(original[i], ordered[i])) continue;
            var span = xml.Spans[xml.Index(original[i])];
            yield return new(span.Start, span.End - span.Start, xml.RawElement(ordered[i]));
        }
    }

    /// <summary>Moves a regular scene to a zero-based index without changing its identity or start flag.</summary>
    public void ReorderScene(StoryScene scene, int index)
    {
        var graph = ReadCourseGraph(); var owner = OwnedCourseScene(graph, scene);
        if (index < 0 || index >= graph.Scenes.Length) throw new ArgumentOutOfRangeException(nameof(index));
        var next = graph.Scenes.ToList(); var previous = next.IndexOf(owner); if (previous == index) return;
        next.RemoveAt(previous); next.Insert(index, owner);
        CommitCourse(graph, CourseOrderPatches(graph.Xml, graph.Scenes, next.ToArray()));
    }

    /// <summary>Moves a slide to a zero-based destination index; -1 appends. Slide parts and explicit triggers are unchanged.</summary>
    public void MoveSlide(StorySlide slide, StoryScene destination, int index = -1)
    {
        var graph = ReadCourseGraph(); var source = OwnedCourseSlide(graph, slide); var target = OwnedCourseScene(graph, destination);
        var sourceList = source.Reference.Parent!; var targetList = Child(target, "sldIdLst")!;
        if (ReferenceEquals(source.Scene, target))
        {
            var original = sourceList.Elements().ToArray(); var next = original.ToList(); next.Remove(source.Reference);
            if (index == -1) index = next.Count;
            if (index < 0 || index > next.Count) throw new ArgumentOutOfRangeException(nameof(index));
            next.Insert(index, source.Reference);
            CommitCourse(graph, CourseOrderPatches(graph.Xml, original, next.ToArray())); return;
        }
        EnsureCourseSourceRemainsUsable(graph, source.Scene);
        EnsureCourseEntryIsMapped(target);
        var children = targetList.Elements().ToArray(); if (index == -1) index = children.Length;
        if (index < 0 || index > children.Length) throw new ArgumentOutOfRangeException(nameof(index));
        var fragment = SealObjectNamespaces(graph.Xml, source.Reference);
        var insert = index == children.Length ? graph.Xml.AppendChild(targetList, fragment)
            : new TextPatch(graph.Xml.Spans[graph.Xml.Index(children[index])].Start, 0, fragment);
        CommitCourse(graph, [graph.Xml.RemoveElement(source.Reference), insert]);
    }

    private static void EnsureCourseSourceRemainsUsable(CourseGraph graph, XElement source)
    {
        EnsureCourseEntryIsMapped(source);
        var start = A(graph.Xml.Document.Root, "pG");
        var explicitStart = graph.Scenes.FirstOrDefault(s => A(s, "g").Equals(start, StringComparison.OrdinalIgnoreCase));
        var entry = explicitStart ?? graph.Scenes.FirstOrDefault();
        if (ReferenceEquals(entry, source) && Child(source, "sldIdLst")!.Elements().Count() == 1)
            throw new NotSupportedException("Choose another starting scene before moving this scene's last slide.");
    }

    private static void EnsureCourseEntryIsMapped(XElement scene)
    {
        var primary = A(scene, "primaryId");
        if (primary.Length > 0 && !IsEmptySourceId(primary))
            throw new NotSupportedException("This scene has an explicit entry identity that is not yet mapped for cross-scene slide movement.");
        if (A(scene, "sceneType") is not ("" or "scene"))
            throw new NotSupportedException("This scene type is not yet mapped for cross-scene slide movement.");
    }

    /// <summary>Creates an independent scene containing the selected existing slide. It does not clone content or invent a blank slide.</summary>
    public StoryScene CreateSceneFromSlide(StorySlide slide, string name)
    {
        name = CourseSceneName(name); var graph = ReadCourseGraph(); var source = OwnedCourseSlide(graph, slide);
        EnsureCourseSourceRemainsUsable(graph, source.Scene);
        var id = Guid.NewGuid().ToString(); var ns = graph.List.Name.Namespace;
        var node = NewCourseSceneNode(id, Guid.NewGuid().ToString(), name, ns);
        var raw = node.ToString(SaveOptions.DisableFormatting); var wrapper = new LexicalXml(raw);
        raw = LexicalXml.Apply(raw, [wrapper.AppendChild(wrapper.Document.Root!.Elements().Single(), SealObjectNamespaces(graph.Xml, source.Reference))]);
        StoryScene? result = null;
        RunTransaction(() =>
        {
            CommitCourse(graph, [graph.Xml.RemoveElement(source.Reference), graph.Xml.AppendChild(graph.List, raw)]);
            result = Scenes.Single(s => s.Id == id);
        });
        return result!;
    }

    private static XElement NewCourseSceneNode(string id, string versionId, string name, XNamespace ns) =>
        new(ns + "scene", new XAttribute("g", id), new XAttribute("verG", versionId), new XAttribute("name", name),
            new XAttribute("desc", ""), new XAttribute("primaryId", Guid.Empty), new XAttribute("sceneType", "scene"),
            new XAttribute("collapse", "false"), new XElement(ns + "sldIdLst"));

    /// <summary>Removes an empty regular scene after checking all remaining XML for references to its identities.</summary>
    public void DeleteEmptyScene(StoryScene scene)
    {
        var graph = ReadCourseGraph(); var owner = OwnedCourseScene(graph, scene);
        if (Child(owner, "sldIdLst")!.Elements().Any()) throw new NotSupportedException("Move this scene's slides before deleting the empty scene.");
        if (A(graph.Xml.Document.Root, "pG").Equals(scene.Id, StringComparison.OrdinalIgnoreCase) || graph.Scenes.Length == 1)
            throw new NotSupportedException("Keep a regular scene and choose a different starting scene before deletion.");
        var result = LexicalXml.Apply(graph.Xml.Text, [graph.Xml.RemoveElement(owner)]);
        var ids = new[] { A(owner, "g"), A(owner, "verG") }.Where(s => s.Length > 0 && !IsEmptySourceId(s)).ToArray();
        foreach (var name in _entrySizes.Keys.Where(IsXmlPart).ToArray())
        {
            var doc = name == graph.Part.Name ? LexicalXml.Parse(result) : GetPart(name).Current(_edits);
            if (doc.Descendants().Attributes().Where(a => !a.IsNamespaceDeclaration).Any(a => ids.Any(id => ContainsSourceReference(a.Value, id)))
                || doc.DescendantNodes().OfType<XText>().Any(t => ids.Any(id => ContainsSourceReference(t.Value, id))))
                throw new NotSupportedException("This empty scene is still referenced by project content. Update its routes before deleting it.");
        }
        CommitCourse(graph, [graph.Xml.RemoveElement(owner)]);
    }
}
