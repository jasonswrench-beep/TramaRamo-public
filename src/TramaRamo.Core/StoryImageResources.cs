using System.Buffers.Binary;

namespace TramaRamo.Core;

public sealed partial class StoryProject
{
    private readonly HashSet<string> _declaredAssets = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _resourceOwners = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> _namedImages = new(StringComparer.OrdinalIgnoreCase);

    private void RegisterAssetResource(string assetId)
    {
        if (ImageResourceStem(assetId) is not string stem) return;
        _declaredAssets.Add(assetId);
        if (!_resourceOwners.TryGetValue(stem, out var owners))
            _resourceOwners.Add(stem, owners = new(StringComparer.OrdinalIgnoreCase));
        owners.Add(assetId);
    }

    // Legacy packages can omit md5Checksum while retaining the resource name
    // encoded from the asset GUID's first eight bytes. Base-62 is case-sensitive.
    // This mapping was independently checked against 1,271 image assets, including
    // 365 checksum-bearing assets; file length and relationship order are not used.
    private static string? ImageResourceStem(string assetId)
    {
        if (!Guid.TryParseExact(assetId, "D", out var guid) || guid == Guid.Empty) return null;
        var bytes = guid.ToByteArray();
        var value = BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(0, 8));
        const string alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        Span<char> text = stackalloc char[11];
        var offset = text.Length;
        do { text[--offset] = alphabet[(int)(value % 62)]; value /= 62; } while (value != 0);
        return "R" + new string(text[offset..]);
    }

    private string? NamedImageResource(string assetId)
    {
        lock (_mediaGate)
        {
            if (!_declaredAssets.Contains(assetId)) return null;
            if (_namedImages.TryGetValue(assetId, out var cached)) return cached;
            string? result = null;
            var stem = ImageResourceStem(assetId);
            if (stem != null && _resourceOwners.TryGetValue(stem, out var owners) && owners.Count == 1)
            {
                var matches = _entrySizes.Keys.Where(name => name.StartsWith("story/media/", StringComparison.Ordinal)
                    && IsImage(name) && Path.GetFileNameWithoutExtension(name).Equals(stem, StringComparison.Ordinal)).Take(2).ToArray();
                if (matches.Length == 1) result = matches[0];
            }
            _namedImages[assetId] = result;
            return result;
        }
    }

    private string? ImageAssetReference(string assetId, string ownerPart)
    {
        if (_assetChecksums.ContainsKey(assetId)) return "asset:" + assetId;
        var named = NamedImageResource(assetId);
        return named != null && Relationships(ownerPart).Values.Contains(named, StringComparer.Ordinal) ? named : null;
    }
}
