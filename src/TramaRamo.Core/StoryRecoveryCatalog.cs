using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public enum StoryRecoverySourceState
{
    Matching,
    Changed,
    Missing
}

public sealed record StoryRecoveryCandidate(
    string RecoveryDirectory,
    string RecoveryStoryPath,
    string MetadataPath,
    Guid RecoveryId,
    DateTimeOffset CapturedUtc,
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    StoryRecoverySourceState SourceState,
    string SnapshotSha256,
    long PackageSize,
    string PackageSha256,
    IReadOnlyList<StoryRecoveryPartEvidence> Changes);

public sealed record StoryRecoveryDiagnostic(string RecoveryDirectory, string Message);
public sealed record StoryRecoveryCatalogResult(
    IReadOnlyList<StoryRecoveryCandidate> Candidates,
    IReadOnlyList<StoryRecoveryDiagnostic> Diagnostics);

public static partial class StoryRecoveryCatalog
{
    private sealed record CandidateAttestation(string RecoveryRoot, string MetadataSha256);
    private static readonly ConditionalWeakTable<StoryRecoveryCandidate, CandidateAttestation> CandidateAttestations = new();
    private const long MaximumMetadataBytes = 4L * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    static StoryRecoveryCatalog() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static StoryRecoveryCatalogResult Scan(string recoveryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryRoot);
        var root = Path.GetFullPath(recoveryRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var rootInfo = new DirectoryInfo(root);
        if (!rootInfo.Exists || !rootInfo.Name.Equals("Recovery", StringComparison.OrdinalIgnoreCase)
            || rootInfo.Parent == null || !rootInfo.Parent.Name.Equals("StoryCanvas", StringComparison.OrdinalIgnoreCase))
            throw new DirectoryNotFoundException("Choose the existing app-owned StoryCanvas/Recovery directory.");
        for (DirectoryInfo? item = rootInfo; item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Recovery discovery cannot traverse a symbolic link or reparse point.");

        var entries = rootInfo.EnumerateFileSystemInfos().OrderBy(item => item.Name, StringComparer.Ordinal).Take(1025).ToArray();
        if (entries.Length > 1024) throw new NotSupportedException("The recovery catalog exceeds the 1,024-entry limit.");
        var candidates = new List<StoryRecoveryCandidate>();
        var diagnostics = new List<StoryRecoveryDiagnostic>();
        foreach (var entry in entries)
        {
            if (diagnostics.Count >= 1024) break;
            try
            {
                if (entry is not DirectoryInfo directory || (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("A catalog entry is not a real snapshot directory.");
                candidates.Add(ReadCandidate(directory));
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException
                or NotSupportedException or JsonException or System.Xml.XmlException)
            {
                diagnostics.Add(new StoryRecoveryDiagnostic(entry.FullName, exception.Message));
            }
        }
        return new StoryRecoveryCatalogResult(candidates.AsReadOnly(), diagnostics.AsReadOnly());
    }

    private static StoryRecoveryCandidate ReadCandidate(DirectoryInfo directory)
    {
        var members = directory.EnumerateFileSystemInfos().OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();
        if (members.Length != 2 || members.Any(item => (item.Attributes & FileAttributes.ReparsePoint) != 0 || item is not FileInfo)
            || members[0].Name != "recovery.json" || members[1].Name != "recovery.story")
            throw new InvalidDataException("A recovery snapshot must contain exactly recovery.json and recovery.story.");
        var metadataPath = Path.Combine(directory.FullName, "recovery.json");
        var storyPath = Path.Combine(directory.FullName, "recovery.story");
        var metadataInfo = new FileInfo(metadataPath); var storyInfo = new FileInfo(storyPath);
        if (metadataInfo.Length is < 2 or > MaximumMetadataBytes || storyInfo.Length is < 1 or > uint.MaxValue)
            throw new InvalidDataException("A recovery metadata or package file exceeds its size bounds.");
        var metadataBytes = File.ReadAllBytes(metadataPath);
        if (metadataBytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF })) throw new InvalidDataException("Recovery metadata must be UTF-8 without a byte-order mark.");
        try { _ = StrictUtf8.GetString(metadataBytes); }
        catch (DecoderFallbackException exception) { throw new InvalidDataException("Recovery metadata is not strict UTF-8.", exception); }
        using var document = JsonDocument.Parse(metadataBytes,
            new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 16 });
        var root = document.RootElement;
        RequireProperties(root, "schema", "recoveryId", "capturedUtc", "source", "snapshotSha256", "package", "changes");
        if (root.GetProperty("schema").GetString() != "storycanvas-recovery-v1") throw new InvalidDataException("The recovery metadata schema is unsupported.");
        if (!root.GetProperty("recoveryId").TryGetGuid(out var id) || id == Guid.Empty) throw new InvalidDataException("The recovery identity is invalid.");
        if (!root.GetProperty("capturedUtc").TryGetDateTimeOffset(out var captured) || captured.Offset != TimeSpan.Zero || captured.Year is < 2000 or > 2100)
            throw new InvalidDataException("The recovery timestamp is invalid.");
        var source = root.GetProperty("source"); RequireProperties(source, "path", "size", "sha256");
        var sourcePath = RequiredString(source, "path", 32768);
        if (!Path.IsPathFullyQualified(sourcePath)) throw new InvalidDataException("The recovery source path is not absolute.");
        var sourceSize = RequiredSize(source, "size", long.MaxValue); var sourceSha = RequiredSha(source, "sha256");
        var snapshotSha = RequiredSha(root, "snapshotSha256");
        var package = root.GetProperty("package"); RequireProperties(package, "file", "size", "sha256");
        if (package.GetProperty("file").GetString() != "recovery.story") throw new InvalidDataException("The recovery package filename is invalid.");
        var packageSize = RequiredSize(package, "size", uint.MaxValue); var packageSha = RequiredSha(package, "sha256");
        if (packageSize != storyInfo.Length || HashFile(storyPath) != packageSha) throw new InvalidDataException("The recovery package bytes do not match metadata.");

        var changesElement = root.GetProperty("changes");
        if (changesElement.ValueKind != JsonValueKind.Array || changesElement.GetArrayLength() is < 1 or > 30000)
            throw new InvalidDataException("The recovery change list is empty or too large.");
        var changes = new List<StoryRecoveryPartEvidence>(); string? previous = null; long changedBytes = 0;
        foreach (var item in changesElement.EnumerateArray())
        {
            RequireProperties(item, "part", "kind", "size", "sha256");
            var part = RequiredString(item, "part", 4096);
            if (part.StartsWith('/') || part.Contains('\\') || part.Split('/').Any(segment => segment is "" or "." or "..")
                || previous != null && StringComparer.Ordinal.Compare(previous, part) >= 0)
                throw new InvalidDataException("The recovery change list contains an unsafe, duplicate or unordered part.");
            previous = part;
            if (!Enum.TryParse<StoryRecoveryPartKind>(RequiredString(item, "kind", 16), false, out var kind))
                throw new InvalidDataException("The recovery change kind is invalid.");
            var size = RequiredSize(item, "size", 128L * 1024 * 1024);
            var sha = item.GetProperty("sha256").ValueKind == JsonValueKind.String ? item.GetProperty("sha256").GetString()! : throw new InvalidDataException("The recovery change hash is invalid.");
            if (kind == StoryRecoveryPartKind.Removed ? size != 0 || sha.Length != 0 : !IsSha(sha))
                throw new InvalidDataException("The recovery change size/hash does not match its kind.");
            if (kind != StoryRecoveryPartKind.Removed)
            {
                if (changedBytes > 512L * 1024 * 1024 - size) throw new InvalidDataException("The recovery change payload exceeds 512 MiB.");
                changedBytes += size;
            }
            changes.Add(new StoryRecoveryPartEvidence(part, kind, size, sha));
        }
        var canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "storycanvas-recovery-plan-v1",
            source = new { path = sourcePath, size = sourceSize, sha256 = sourceSha },
            changes = changes.Select(change => new
            {
                part = change.PartName, kind = change.Kind.ToString(), size = change.Size, sha256 = change.Sha256
            }).ToArray()
        });
        if (Convert.ToHexString(SHA256.HashData(canonical)) != snapshotSha) throw new InvalidDataException("The recovery snapshot evidence hash is invalid.");
        VerifyChangedParts(storyPath, changes);
        _ = StoryProject.Open(storyPath);
        var sourceState = GetSourceState(sourcePath, sourceSize, sourceSha);
        var candidate = new StoryRecoveryCandidate(directory.FullName, storyPath, metadataPath, id, captured,
            sourcePath, sourceSize, sourceSha, sourceState, snapshotSha, packageSize, packageSha, changes.AsReadOnly());
        CandidateAttestations.Add(candidate, new CandidateAttestation(directory.Parent!.FullName, HashFile(metadataPath)));
        return candidate;
    }

    private static void VerifyChangedParts(string storyPath, IReadOnlyList<StoryRecoveryPartEvidence> changes)
    {
        using var archive = new ZipArchive(File.OpenRead(storyPath), ZipArchiveMode.Read, leaveOpen: false,
            entryNameEncoding: Encoding.GetEncoding(437));
        if (archive.Entries.GroupBy(entry => entry.FullName, StringComparer.Ordinal).Any(group => group.Count() != 1))
            throw new InvalidDataException("The recovery package has duplicate ZIP members.");
        foreach (var change in changes)
        {
            var entry = archive.GetEntry(change.PartName);
            if (change.Kind == StoryRecoveryPartKind.Removed)
            {
                if (entry != null) throw new InvalidDataException("A removed recovery part is still present.");
                continue;
            }
            if (entry == null || entry.Length != change.Size) throw new InvalidDataException("A changed recovery part is missing or has the wrong size.");
            using var stream = entry.Open();
            if (Convert.ToHexString(SHA256.HashData(stream)) != change.Sha256)
                throw new InvalidDataException("A changed recovery part has the wrong hash.");
        }
    }

    private static StoryRecoverySourceState GetSourceState(string path, long size, string sha)
    {
        if (!File.Exists(path)) return StoryRecoverySourceState.Missing;
        var info = new FileInfo(path);
        return info.Length == size && HashFile(path) == sha ? StoryRecoverySourceState.Matching : StoryRecoverySourceState.Changed;
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void RequireProperties(JsonElement value, params string[] expected)
    {
        if (value.ValueKind != JsonValueKind.Object) throw new InvalidDataException("A recovery JSON record is not an object.");
        var names = value.EnumerateObject().Select(property => property.Name).ToArray();
        if (names.Length != expected.Length || !new HashSet<string>(names, StringComparer.Ordinal).SetEquals(expected))
            throw new InvalidDataException("A recovery JSON record is outside the closed schema.");
    }

    private static string RequiredString(JsonElement parent, string name, int maximum)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException(name + " must be a string.");
        var result = value.GetString()!;
        if (string.IsNullOrWhiteSpace(result) || result.Length > maximum || result.Any(character => char.IsControl(character)))
            throw new InvalidDataException(name + " is blank, unsafe or too long.");
        return result;
    }

    private static long RequiredSize(JsonElement parent, string name, long maximum)
    {
        var value = parent.GetProperty(name);
        if (!value.TryGetInt64(out var result) || result < 0 || result > maximum) throw new InvalidDataException(name + " is outside its size bound.");
        return result;
    }

    private static string RequiredSha(JsonElement parent, string name)
    {
        var value = parent.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || !IsSha(value.GetString()!)) throw new InvalidDataException(name + " is not an uppercase SHA-256 value.");
        return value.GetString()!;
    }

    private static bool IsSha(string value) => value.Length == 64 && value == value.ToUpperInvariant() && value.All(Uri.IsHexDigit);
}
