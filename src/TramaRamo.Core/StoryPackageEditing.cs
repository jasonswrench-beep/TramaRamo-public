using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    // Byte arrays in snapshots are private immutable versions. History shares
    // them rather than copying large media on every ordinary text edit.
    private sealed record ProjectSnapshot(Dictionary<Slot, string> Edits,
        Dictionary<string, byte[]> Parts, HashSet<string> Removed)
    {
        public static ProjectSnapshot Empty() => new([], new(StringComparer.Ordinal), new(StringComparer.Ordinal));
    }
    private readonly Dictionary<string, long> _sourceEntrySizes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PartDocument> _sourceParts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _partOverrides = new(StringComparer.Ordinal);
    private readonly HashSet<string> _removedParts = new(StringComparer.Ordinal);

    private ProjectSnapshot CaptureSnapshot() => new(new(_edits), new(_partOverrides, StringComparer.Ordinal), new(_removedParts, StringComparer.Ordinal));
    private static bool EqualParts(ProjectSnapshot a, ProjectSnapshot b) => a.Removed.SetEquals(b.Removed)
        && a.Parts.Count == b.Parts.Count && a.Parts.All(p => b.Parts.TryGetValue(p.Key, out var bytes)
            && (ReferenceEquals(p.Value, bytes) || p.Value.AsSpan().SequenceEqual(bytes)));
    private static bool EqualSnapshots(ProjectSnapshot a, ProjectSnapshot b) => EqualEdits(a.Edits, b.Edits) && EqualParts(a, b);
    private bool IsPartChanged(string name) => _partOverrides.ContainsKey(name) || _edits.Keys.Any(k => k.Part == name);

    /// <summary>Returns a detached copy of the current part, including applied edits.</summary>
    public byte[] GetPackagePartBytes(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        lock (_mediaGate) return CurrentPartBytes(name);
    }

    private byte[] CurrentPartBytes(string name)
    {
        if (_edits.Keys.Any(k => k.Part == name))
        {
            var part = GetPart(name);
            return part.Encode(part.PatchedText(_edits));
        }
        return ReadBytes(name, 128 * 1024 * 1024);
    }

    /// <summary>
    /// Applies explicit full-part changes as one authoring action. Callers own
    /// source-format identifiers, XML content, relationship and content-type
    /// updates. This primitive does not invent native object/slide metadata.
    /// Validation and model refresh finish before history can be committed.
    /// </summary>
    public void ApplyPackageChanges(IReadOnlyDictionary<string, byte[]> replacements,
        IReadOnlyDictionary<string, byte[]> additions, IReadOnlyCollection<string> removals)
    {
        ArgumentNullException.ThrowIfNull(replacements);
        ArgumentNullException.ThrowIfNull(additions);
        ArgumentNullException.ThrowIfNull(removals);
        lock (_mediaGate)
        {
            var before = CaptureSnapshot();
            var next = CaptureSnapshot();
            var removed = new HashSet<string>(removals, StringComparer.Ordinal);
            if (removed.Count != removals.Count || removed.Any(string.IsNullOrEmpty)) throw new ArgumentException("Remove each exact part at most once.");
            if (removed.Any(n => replacements.ContainsKey(n) || additions.ContainsKey(n)) || additions.Keys.Any(replacements.ContainsKey))
                throw new ArgumentException("A part cannot appear in more than one change set.");
            foreach (var name in replacements.Keys.Concat(removed))
                if (!_entrySizes.ContainsKey(name)) throw new InvalidDataException("Missing changed project part: " + name);
            var folded = _entrySizes.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var name in additions.Keys)
            {
                PreservingZip.ValidateAddedName(name);
                if (!folded.Add(name) || _sourceEntrySizes.Keys.Any(n => n != name && n.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("The added part has an ambiguous existing name: " + name);
            }
            foreach (var pair in replacements.Concat(additions))
            {
                ArgumentNullException.ThrowIfNull(pair.Value);
                if (pair.Value.Length > 128 * 1024 * 1024) throw new NotSupportedException("A changed part exceeds the 128 MiB editing limit.");
                // Clone before parsing or storing: neither a caller nor a media
                // consumer can later mutate an Undo/saved version's bytes.
                var bytes = pair.Value.ToArray();
                if (IsXmlPart(pair.Key))
                {
                    if (bytes.Length > MaxXmlBytes) throw new NotSupportedException("A changed XML part exceeds the 64 MiB editing limit.");
                    _ = new PartDocument(pair.Key, bytes);
                }
                if (_entrySizes.TryGetValue(pair.Key, out var currentSize)
                    && (currentSize == bytes.LongLength || _edits.Keys.Any(k => k.Part == pair.Key))
                    && CurrentPartBytes(pair.Key).AsSpan().SequenceEqual(bytes)) continue;
                foreach (var key in next.Edits.Keys.Where(k => k.Part == pair.Key).ToArray()) next.Edits.Remove(key);
                next.Removed.Remove(pair.Key);
                if (_sourceEntrySizes.TryGetValue(pair.Key, out var sourceSize) && sourceSize == bytes.LongLength
                    && OriginalPartBytes(pair.Key).AsSpan().SequenceEqual(bytes)) next.Parts.Remove(pair.Key);
                else next.Parts[pair.Key] = bytes;
            }
            foreach (var name in removed)
            {
                foreach (var key in next.Edits.Keys.Where(k => k.Part == name).ToArray()) next.Edits.Remove(key);
                next.Parts.Remove(name);
                if (_sourceEntrySizes.ContainsKey(name)) next.Removed.Add(name);
            }
            if (EqualSnapshots(before, next)) return;
            var changed = replacements.Keys.Concat(additions.Keys).Concat(removed).ToHashSet(StringComparer.Ordinal);
            try
            {
                RestoreSnapshot(next);
                ValidatePackageGraph(changed, removed, additions.Keys);
            }
            catch
            {
                RestoreSnapshot(before);
                throw;
            }
            _undo.Push(before); _redo.Clear();
        }
    }

    private static bool IsXmlPart(string name) => name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
    private byte[] OriginalPartBytes(string name)
    {
        if (_sourceParts.TryGetValue(name, out var part)) return part.Encode(part.Original.Text);
        using var zip = new System.IO.Compression.ZipArchive(File.OpenRead(FilePath), System.IO.Compression.ZipArchiveMode.Read,
            leaveOpen: false, entryNameEncoding: LegacyZipEncoding);
        return ReadEntry(zip.GetEntry(name) ?? throw new IOException("The source project changed while open."));
    }

    private void RestoreSnapshot(ProjectSnapshot snapshot)
    {
        lock (_mediaGate)
        {
            if (EqualParts(CaptureSnapshot(), snapshot)) { ReplaceEdits(snapshot.Edits); return; }
            var catalog = new Dictionary<string, long>(_sourceEntrySizes, StringComparer.Ordinal);
            foreach (var name in snapshot.Removed) catalog.Remove(name);
            foreach (var pair in snapshot.Parts) catalog[pair.Key] = pair.Value.LongLength;
            if (!catalog.ContainsKey("story/story.xml")) throw new InvalidDataException("The project root cannot be removed.");
            if (catalog.Count > 30000 || catalog.Values.Sum() > 4L * 1024 * 1024 * 1024)
                throw new NotSupportedException("The changed project exceeds the supported package limits.");
            foreach (var part in _sourceParts.Values) part.Invalidate();
            _parts.Clear(); _partOverrides.Clear(); _removedParts.Clear(); _entrySizes.Clear(); _edits.Clear();
            foreach (var pair in snapshot.Parts) _partOverrides.Add(pair.Key, pair.Value);
            foreach (var name in snapshot.Removed) _removedParts.Add(name);
            foreach (var pair in catalog) _entrySizes.Add(pair.Key, pair.Value);
            foreach (var pair in snapshot.Edits) _edits.Add(pair.Key, pair.Value);
            _slideCache.Clear(); _relationships.Clear(); _thumbnails.Clear();
            _layouts.Clear(); _layoutMasters.Clear(); _placeholders.Clear(); _inheritedCache.Clear();
            _assetChecksums.Clear(); _resolvedAssets.Clear(); _declaredAssets.Clear(); _resourceOwners.Clear(); _namedImages.Clear();
            _imageIndexBuilt = false;
            _story = GetPart("story/story.xml");
            _summary = _entrySizes.ContainsKey("docProps/summary.xml") ? GetPart("docProps/summary.xml") : null;
            AppVersion = _entrySizes.ContainsKey("docProps/app.xml")
                ? GetPart("docProps/app.xml").Current(_edits).Descendants().FirstOrDefault(e => e.Name.LocalName == "AppVersion")?.Value ?? "Unknown" : "Unknown";
            var root = _story.Current(_edits).Root;
            var size = Child(root, "propLst")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "sz" && Number(e, "w", 0) > 0 && Number(e, "h", 0) > 0)
                ?? root?.Descendants().FirstOrDefault(e => e.Name.LocalName == "sz" && Number(e, "w", 0) > 0 && Number(e, "h", 0) > 0);
            CanvasWidth = Number(size, "w", 720); CanvasHeight = Number(size, "h", 540);
            FontScale = ComputeFontScale(CanvasWidth, CanvasHeight);
            foreach (var media in root?.Descendants().Where(e => e.Name.LocalName == "media") ?? [])
            {
                var checksum = media.Descendants().FirstOrDefault(e => e.Name.LocalName == "md5Checksum")?.Elements().FirstOrDefault(e => e.Name.LocalName == "stream")?.Value;
                var id = A(media, "g"); RegisterAssetResource(id);
                if (id.Length > 0 && checksum?.Length == 32) _assetChecksums[id] = checksum;
            }
            Media = catalog.Where(e => e.Key.StartsWith("story/media/", StringComparison.Ordinal) && !e.Key.EndsWith('/'))
                .Select(e => new StoryMedia(e.Key, Path.GetFileName(e.Key), e.Value)).ToList();
            LoadRenderTemplates(); RebuildModels();
        }
    }

    private void ValidatePackageGraph(HashSet<string> changed, HashSet<string> removed, IEnumerable<string> added)
    {
        foreach (var name in _entrySizes.Keys.Where(n => n.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)).ToArray())
        {
            var owner = RelationshipOwner(name);
            var strict = changed.Contains(name);
            if (owner.Length > 0 && !_entrySizes.ContainsKey(owner) && (strict || removed.Contains(owner)))
                throw new InvalidDataException("Remove or reassign the relationship part owned by " + owner);
            var root = GetPart(name).Current(_edits).Root!;
            if (root.Name.LocalName != "Relationships") throw new InvalidDataException("Invalid relationship part: " + name);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rel in root.Elements().Where(e => e.Name.LocalName == "Relationship"))
            {
                var id = A(rel, "Id"); var target = A(rel, "Target"); var mode = A(rel, "TargetMode");
                if (strict && (id.Length == 0 || !ids.Add(id) || target.Length == 0 || A(rel, "Type").Length == 0 || mode is not ("" or "Internal" or "External")))
                    throw new InvalidDataException("Changed relationships need unique IDs, a type and a valid target/mode.");
                if (mode.Equals("External", StringComparison.OrdinalIgnoreCase)) continue;
                var resolved = RelationshipTarget(owner, target);
                if (!_entrySizes.ContainsKey(resolved) && (strict || removed.Contains(resolved)))
                    throw new InvalidDataException("An internal relationship still points to a missing part: " + resolved);
            }
        }
        // These known source references must not silently disappear from the
        // loader's scene list after a caller unlinks/removes relationship IDs.
        var rels = Relationships("story/story.xml");
        var storyRoot = _story.Current(_edits).Root!;
        foreach (var scene in storyRoot.Descendants().Where(e => e.Name.LocalName == "scene" && e.Parent?.Name.LocalName is "sceneLst" or "bankLst"))
            foreach (var id in Child(scene, "sldIdLst")?.Elements() ?? [])
                if (!rels.TryGetValue(id.Value.Trim(), out var target) || !_entrySizes.ContainsKey(target))
                    throw new InvalidDataException("A scene still contains a missing slide relationship: " + id.Value);
        foreach (var slide in Slides.Where(s => changed.Contains(s.PartName)))
            foreach (var objects in new[] { slide.Objects }.Concat(slide.Layers.Select(l => l.Objects)))
                if (objects.Any(o => o.Id.Length == 0) || objects.GroupBy(o => o.Id, StringComparer.Ordinal).Any(g => g.Count() > 1))
                    throw new InvalidDataException("Changed slides need unique object IDs within each layer.");

        const string typesName = "[Content_Types].xml";
        if (_sourceEntrySizes.ContainsKey(typesName) && !_entrySizes.ContainsKey(typesName))
            throw new InvalidDataException("The package content-type catalog cannot be removed.");
        if (!_entrySizes.ContainsKey(typesName)) return;
        var types = GetPart(typesName).Current(_edits).Root!;
        if (types.Name.LocalName != "Types") throw new InvalidDataException("Invalid package content-type catalog.");
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in types.Elements())
        {
            var contentType = A(entry, "ContentType");
            if (entry.Name.LocalName == "Default")
            {
                if (!defaults.TryAdd(A(entry, "Extension"), contentType) || A(entry, "Extension").Length == 0 || contentType.Length == 0)
                    throw new InvalidDataException("Content-type defaults must be unique and nonempty.");
            }
            else if (entry.Name.LocalName == "Override")
            {
                var target = Uri.UnescapeDataString(A(entry, "PartName").TrimStart('/'));
                if (!overrides.TryAdd(target, contentType) || target.Length == 0 || contentType.Length == 0)
                    throw new InvalidDataException("Content-type overrides must be unique and nonempty.");
                if (!_entrySizes.ContainsKey(target) && (removed.Contains(target) || changed.Contains(typesName)))
                    throw new InvalidDataException("A content-type override still names a missing part: " + target);
            }
        }
        foreach (var name in added.Concat(changed.Contains(typesName) ? _entrySizes.Keys : []).Where(n => n != typesName && !n.EndsWith('/')))
            if (!overrides.ContainsKey(name) && !defaults.ContainsKey(Path.GetExtension(name).TrimStart('.')))
                throw new InvalidDataException("Declare a content type for the project part: " + name);
    }

    private static string RelationshipOwner(string name)
    {
        if (name == "_rels/.rels") return "";
        if (name.StartsWith("_rels/", StringComparison.Ordinal) && name.EndsWith(".rels", StringComparison.Ordinal)) return name[6..^5];
        var marker = name.LastIndexOf("/_rels/", StringComparison.Ordinal);
        if (marker < 0 || !name.EndsWith(".rels", StringComparison.Ordinal)) throw new InvalidDataException("Invalid relationship-part path: " + name);
        return name[..(marker + 1)] + name[(marker + 7)..^5];
    }

    private static string RelationshipTarget(string owner, string target)
    {
        if (target.Length == 0 || target.Contains('\\') || Uri.TryCreate(target, UriKind.Absolute, out _) && !target.StartsWith('/'))
            throw new InvalidDataException("Internal relationships require a package-relative URI.");
        var path = Uri.UnescapeDataString(target.Split('#')[0].Split('?')[0]);
        var folder = owner.Contains('/') ? owner[..(owner.LastIndexOf('/') + 1)] : "";
        var segments = new List<string>();
        foreach (var segment in (path.StartsWith('/') ? path[1..] : folder + path).Split('/'))
        {
            if (segment is "" or ".") continue;
            if (segment == "..")
            {
                if (segments.Count == 0) throw new InvalidDataException("An internal relationship escapes the package root.");
                segments.RemoveAt(segments.Count - 1);
            }
            else
            {
                if (segment.Contains('\\') || segment.Contains(':') || segment.Any(char.IsControl)) throw new InvalidDataException("Unsafe internal relationship target.");
                segments.Add(segment);
            }
        }
        return string.Join('/', segments);
    }
}
