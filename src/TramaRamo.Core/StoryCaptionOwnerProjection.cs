using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace TramaRamo.Core;

/// <summary>
/// Why a native caption reference could not be resolved. The projection reports a reason and never guesses an owner.
/// </summary>
public enum StoryCaptionOwnerUnresolvedReason
{
    None,
    MissingCaptionId,
    NoMediaEntry,
    AmbiguousMediaEntry,
    NotCaptionMedia,
    InvalidChecksumOrSize,
    NoContentMatch,
    AmbiguousContentMatch,
    SizeMismatch,
    MissingSlideRelationship,
    MediaListMismatch
}

/// <summary>
/// Read-only evidence for one native audio caption reference:
/// <c>&lt;sound&gt;/&lt;sndProps @ccG&gt;</c> → <c>story/story.xml</c> <c>&lt;media type="Vtt" g=ccG&gt;</c> → the unique
/// <c>story/media/*.vtt</c> member whose MD5 and length equal the entry's <c>md5Checksum/stream</c> and <c>@bytes</c>,
/// cross-checked by a relationship from the same slide to that member and by the duplicated media list in
/// <c>story/theme/theme.xml</c>. When any link is missing or ambiguous, <see cref="CaptionPartName"/> is empty and
/// <see cref="UnresolvedReason"/> says why. Video captions, language, default-track and playback are not projected.
/// </summary>
public sealed record StoryCaptionOwnerProjection(
    string SlidePartName,
    string OwnerElementName,
    string OwnerObjectId,
    string CaptionMediaId,
    StoryCaptionOwnerUnresolvedReason UnresolvedReason,
    string CaptionPartName,
    string MediaDisplayNameSourceValue,
    long DeclaredBytes,
    string DeclaredMd5,
    string SlideRelationshipId)
{
    public bool IsResolved => UnresolvedReason == StoryCaptionOwnerUnresolvedReason.None;
}

public sealed partial class StoryProject
{
    private const string CaptionOwnerStoryPart = "story/story.xml";
    private const string CaptionOwnerThemePart = "story/theme/theme.xml";

    /// <summary>
    /// Projects native audio caption ownership from exact package evidence without changing package bytes, history or
    /// dirty state. It returns an empty list when the package exceeds the closed bounds.
    /// </summary>
    public IReadOnlyList<StoryCaptionOwnerProjection> GetCaptionOwnerProjection()
    {
        lock (_mediaGate)
        {
            var slides = _entrySizes.Keys
                .Where(name => name.StartsWith("story/slides/", StringComparison.Ordinal)
                    && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !name.Contains("/_rels/")
                    && _entrySizes[name] > 0 && _entrySizes[name] <= MaxXmlBytes)
                .OrderBy(name => name, StringComparer.Ordinal).Take(4097).ToArray();
            if (slides.Length > 4096) return Array.Empty<StoryCaptionOwnerProjection>();

            var references = new List<(string Slide, XElement Sound, string CaptionId)>();
            foreach (var slide in slides)
            {
                XElement? root;
                try { root = GetPart(slide).Current(_edits).Root; }
                catch (Exception error) when (IsCaptionOwnerEvidenceError(error)) { continue; }
                if (root == null) continue;
                foreach (var sound in root.Descendants().Where(element => element.Name.LocalName == "sound"))
                {
                    var properties = sound.Elements().Where(element => element.Name.LocalName == "sndProps").ToArray();
                    if (properties.Length != 1 || properties[0].Attribute("ccG") == null) continue;
                    references.Add((slide, sound, A(properties[0], "ccG")));
                    if (references.Count > 4096) return Array.Empty<StoryCaptionOwnerProjection>();
                }
            }
            if (references.Count == 0) return Array.Empty<StoryCaptionOwnerProjection>();

            var storyMedia = CaptionOwnerMediaList(CaptionOwnerStoryPart);
            var themeMedia = CaptionOwnerMediaList(CaptionOwnerThemePart);

            var vttMembers = _entrySizes
                .Where(pair => pair.Key.StartsWith("story/media/", StringComparison.Ordinal)
                    && pair.Key.EndsWith(".vtt", StringComparison.OrdinalIgnoreCase)
                    && pair.Value > 0 && pair.Value <= 8 * 1024 * 1024)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal).Take(1025).ToArray();
            if (vttMembers.Length > 1024) return Array.Empty<StoryCaptionOwnerProjection>();
            var md5ByMember = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var member in vttMembers)
            {
                var bytes = ReadBytes(member.Key, 8 * 1024 * 1024);
                if (bytes.LongLength != member.Value) return Array.Empty<StoryCaptionOwnerProjection>();
                md5ByMember.Add(member.Key, Convert.ToHexString(MD5.HashData(bytes)));
            }

            var inbound = GetCaptionResourceInventory().ToDictionary(item => item.PartName,
                item => item.InboundRelationships, StringComparer.Ordinal);

            var result = new List<StoryCaptionOwnerProjection>(references.Count);
            foreach (var (slide, sound, captionId) in references)
            {
                var ownerId = A(sound, "g");
                StoryCaptionOwnerProjection Unresolved(StoryCaptionOwnerUnresolvedReason reason, string display = "",
                    long declaredBytes = -1, string declaredMd5 = "") =>
                    new(slide, sound.Name.LocalName, ownerId, captionId, reason, "", display, declaredBytes, declaredMd5, "");

                if (!Guid.TryParseExact(captionId, "D", out _)) { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.MissingCaptionId)); continue; }
                var entries = storyMedia.Where(entry => A(entry, "g") == captionId).Take(2).ToArray();
                if (entries.Length == 0) { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.NoMediaEntry)); continue; }
                if (entries.Length > 1) { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.AmbiguousMediaEntry)); continue; }
                var entry = entries[0];
                var display = A(entry, "displayName");
                if (A(entry, "type") != "Vtt") { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.NotCaptionMedia, display)); continue; }

                var bytesText = A(entry, "bytes");
                var checksum = entry.Elements().Where(element => element.Name.LocalName == "md5Checksum").ToArray();
                var stream = checksum.Length == 1
                    ? checksum[0].Elements().Where(element => element.Name.LocalName == "stream").ToArray() : [];
                var md5 = stream.Length == 1 ? stream[0].Value : "";
                if (!long.TryParse(bytesText, NumberStyles.None, CultureInfo.InvariantCulture, out var declared)
                    || declared <= 0 || bytesText != declared.ToString(CultureInfo.InvariantCulture)
                    || md5.Length != 32 || !md5.All(Uri.IsHexDigit))
                {
                    result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.InvalidChecksumOrSize, display)); continue;
                }

                var matches = md5ByMember.Where(pair => pair.Value.Equals(md5, StringComparison.OrdinalIgnoreCase))
                    .Select(pair => pair.Key).Take(2).ToArray();
                if (matches.Length == 0) { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.NoContentMatch, display, declared, md5)); continue; }
                if (matches.Length > 1) { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.AmbiguousContentMatch, display, declared, md5)); continue; }
                var member = matches[0];
                if (_entrySizes[member] != declared) { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.SizeMismatch, display, declared, md5)); continue; }

                var relationship = inbound.TryGetValue(member, out var relationships)
                    ? relationships.FirstOrDefault(item => item.SourcePartName == slide) : null;
                if (relationship == null) { result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.MissingSlideRelationship, display, declared, md5)); continue; }

                var themeEntries = themeMedia.Where(item => A(item, "g") == captionId).Take(2).ToArray();
                if (themeEntries.Length > 1 || themeEntries.Length == 1 && !XNode.DeepEquals(themeEntries[0], entry))
                {
                    result.Add(Unresolved(StoryCaptionOwnerUnresolvedReason.MediaListMismatch, display, declared, md5)); continue;
                }

                result.Add(new StoryCaptionOwnerProjection(slide, sound.Name.LocalName, ownerId, captionId,
                    StoryCaptionOwnerUnresolvedReason.None, member, display, declared, md5, relationship.RelationshipId));
            }
            return result.AsReadOnly();
        }
    }

    private IReadOnlyList<XElement> CaptionOwnerMediaList(string partName)
    {
        if (!_entrySizes.TryGetValue(partName, out var size) || size <= 0 || size > MaxXmlBytes) return Array.Empty<XElement>();
        try
        {
            var root = GetPart(partName).Current(_edits).Root;
            if (root == null) return Array.Empty<XElement>();
            return root.Descendants().Where(element => element.Name.LocalName == "mediaLst")
                .SelectMany(list => list.Elements().Where(element => element.Name.LocalName == "media"))
                .Take(16385).ToArray();
        }
        catch (Exception error) when (IsCaptionOwnerEvidenceError(error))
        {
            return Array.Empty<XElement>();
        }
    }

    private static bool IsCaptionOwnerEvidenceError(Exception error) => error is InvalidDataException
        or InvalidOperationException or IOException or NotSupportedException or System.Xml.XmlException;
}
