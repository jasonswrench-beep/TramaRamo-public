using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryCrashSessionMarkerPlan(
    Guid SessionId,
    DateTimeOffset StartedUtc,
    string SessionRoot,
    string MarkerPath,
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    long MarkerSize,
    string MarkerSha256);

public sealed partial class StoryProject
{
    private sealed record CrashMarkerPlanAttestation(Guid ProjectIdentity, byte[] MarkerBytes);
    private readonly ConditionalWeakTable<StoryCrashSessionMarkerPlan, CrashMarkerPlanAttestation> _crashMarkerPlans = new();

    public StoryCrashSessionMarkerPlan CreateCrashSessionMarkerPlan(
        string sessionRoot, Guid sessionId, DateTimeOffset startedUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionRoot);
        if (sessionId == Guid.Empty) throw new ArgumentException("A nonempty session identity is required.", nameof(sessionId));
        if (startedUtc.Offset != TimeSpan.Zero || startedUtc.Year is < 2000 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(startedUtc), "Use a bounded UTC session timestamp.");
        lock (_mediaGate)
        {
            var root = Path.GetFullPath(sessionRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (root == Path.GetPathRoot(root) || !Directory.Exists(root))
                throw new DirectoryNotFoundException("The app-owned StoryCanvas session directory does not exist.");
            var rootInfo = new DirectoryInfo(root);
            if (!rootInfo.Name.Equals("Session", StringComparison.OrdinalIgnoreCase)
                || rootInfo.Parent == null || !rootInfo.Parent.Name.Equals("StoryCanvas", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Crash markers must stay below an app-owned StoryCanvas/Session directory.");
            for (DirectoryInfo? item = rootInfo; item != null; item = item.Parent)
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Crash-marker planning cannot traverse a symbolic link or reparse point.");
            var markerPath = Path.Combine(root, "active-session.json");
            if (File.Exists(markerPath) || Directory.Exists(markerPath))
                throw new IOException("An active-session marker already exists and must be reviewed before a new one is planned.");

            byte[] sourceHash; long sourceSize;
            using (var source = File.OpenRead(FilePath))
            {
                sourceSize = source.Length; sourceHash = SHA256.HashData(source);
            }
            if (!CryptographicOperations.FixedTimeEquals(sourceHash, _sourceHash))
                throw new IOException("The source project changed outside TramaRamo. Open it again before planning a crash marker.");
            var sourceSha = Convert.ToHexString(sourceHash);
            var markerBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "storycanvas-session-v1",
                sessionId,
                startedUtc,
                source = new { path = FilePath, size = sourceSize, sha256 = sourceSha }
            });
            var plan = new StoryCrashSessionMarkerPlan(sessionId, startedUtc, root, markerPath,
                FilePath, sourceSize, sourceSha, markerBytes.LongLength,
                Convert.ToHexString(SHA256.HashData(markerBytes)));
            _crashMarkerPlans.Add(plan, new CrashMarkerPlanAttestation(_identity, markerBytes));
            return plan;
        }
    }
}
