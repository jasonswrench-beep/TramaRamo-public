using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryPriorSessionMarkerEvidence(
    Guid SessionId,
    DateTimeOffset StartedUtc,
    string MarkerPath,
    long MarkerSize,
    string MarkerSha256,
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    StoryRecoverySourceState SourceState);

public static class StoryPriorSessionMarkerReader
{
    private const long MaximumMarkerBytes = 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static StoryPriorSessionMarkerEvidence Read(string sessionRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionRoot);
        var root = Path.GetFullPath(sessionRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var rootInfo = new DirectoryInfo(root);
        if (!rootInfo.Exists || !rootInfo.Name.Equals("Session", StringComparison.OrdinalIgnoreCase)
            || rootInfo.Parent == null || !rootInfo.Parent.Name.Equals("StoryCanvas", StringComparison.OrdinalIgnoreCase))
            throw new DirectoryNotFoundException("Choose the existing app-owned StoryCanvas/Session directory.");
        for (DirectoryInfo? item = rootInfo; item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Prior-session reading cannot traverse a symbolic link or reparse point.");
        var markerPath = Path.Combine(root, "active-session.json");
        var marker = new FileInfo(markerPath);
        if (!marker.Exists || (marker.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new FileNotFoundException("The active-session marker does not exist as a regular file.", markerPath);
        if (marker.Length is < 2 or > MaximumMarkerBytes)
            throw new InvalidDataException("The active-session marker exceeds its size bounds.");
        var bytes = File.ReadAllBytes(markerPath);
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The active-session marker must be UTF-8 without a byte-order mark.");
        try { _ = StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException error) { throw new InvalidDataException("The active-session marker is not strict UTF-8.", error); }

        try
        {
            using var document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 8 });
            var value = document.RootElement;
            RequireProperties(value, "schema", "sessionId", "startedUtc", "source");
            if (value.GetProperty("schema").GetString() != "storycanvas-session-v1"
                || !value.GetProperty("sessionId").TryGetGuid(out var sessionId) || sessionId == Guid.Empty
                || !value.GetProperty("startedUtc").TryGetDateTimeOffset(out var startedUtc)
                || startedUtc.Offset != TimeSpan.Zero || startedUtc.Year is < 2000 or > 2100)
                throw new InvalidDataException("The prior-session identity, timestamp or schema is invalid.");
            var source = value.GetProperty("source"); RequireProperties(source, "path", "size", "sha256");
            if (source.GetProperty("path").ValueKind != JsonValueKind.String)
                throw new InvalidDataException("The prior-session source path is invalid.");
            var sourcePath = source.GetProperty("path").GetString()!;
            if (sourcePath.Length is < 1 or > 32768 || !Path.IsPathFullyQualified(sourcePath)
                || !source.GetProperty("size").TryGetInt64(out var sourceSize) || sourceSize < 1
                || source.GetProperty("sha256").ValueKind != JsonValueKind.String)
                throw new InvalidDataException("The prior-session source identity is invalid.");
            var sourceSha = source.GetProperty("sha256").GetString()!;
            if (sourceSha.Length != 64 || sourceSha.Any(character => character is not (>= '0' and <= '9') and not (>= 'A' and <= 'F')))
                throw new InvalidDataException("The prior-session source hash is invalid.");
            var state = !File.Exists(sourcePath) ? StoryRecoverySourceState.Missing
                : new FileInfo(sourcePath).Length == sourceSize && HashFile(sourcePath) == sourceSha
                    ? StoryRecoverySourceState.Matching : StoryRecoverySourceState.Changed;
            return new StoryPriorSessionMarkerEvidence(sessionId, startedUtc, markerPath, bytes.LongLength,
                Convert.ToHexString(SHA256.HashData(bytes)), sourcePath, sourceSize, sourceSha, state);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The active-session marker is not strict bounded JSON.", error);
        }
    }

    private static void RequireProperties(JsonElement value, params string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("A prior-session JSON record is not an object.");
        var names = value.EnumerateObject().Select(property => property.Name).ToArray();
        if (names.Length != expected.Length || !new HashSet<string>(names, StringComparer.Ordinal).SetEquals(expected))
            throw new InvalidDataException("A prior-session JSON record is outside the closed schema.");
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
