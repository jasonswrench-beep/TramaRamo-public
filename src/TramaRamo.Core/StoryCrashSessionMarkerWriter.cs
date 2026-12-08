using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace TramaRamo.Core;

public sealed record StoryCrashSessionMarkerWriteResult(
    Guid SessionId,
    string MarkerPath,
    long Size,
    string Sha256);

public sealed record StoryCrashSessionMarkerRemovalResult(
    Guid SessionId,
    string MarkerPath,
    DateTimeOffset CompletedUtc);

public sealed partial class StoryProject
{
    private sealed record WrittenCrashMarkerAttestation(StoryCrashSessionMarkerPlan Plan, byte[] MarkerBytes);
    private readonly ConditionalWeakTable<StoryCrashSessionMarkerPlan, StoryCrashSessionMarkerWriteResult> _writtenCrashPlans = new();
    private readonly ConditionalWeakTable<StoryCrashSessionMarkerWriteResult, WrittenCrashMarkerAttestation> _writtenCrashMarkers = new();

    public StoryCrashSessionMarkerWriteResult WriteCrashSessionMarker(StoryCrashSessionMarkerPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        lock (_mediaGate)
        {
            if (!_crashMarkerPlans.TryGetValue(plan, out var attestation) || attestation.ProjectIdentity != _identity)
                throw new InvalidOperationException("Create a current crash-marker plan from this project before writing.");
            if (_writtenCrashPlans.TryGetValue(plan, out _))
                throw new InvalidOperationException("This crash-marker plan has already been written.");
            VerifyCrashMarkerPlanCurrent(plan, attestation, requireFreshMarker: true);
            var staging = Path.Combine(plan.SessionRoot, ".active-session." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    output.Write(attestation.MarkerBytes);
                    output.Flush(flushToDisk: true);
                }
                if (new FileInfo(staging).Length != plan.MarkerSize || HashCrashFile(staging) != plan.MarkerSha256)
                    throw new InvalidDataException("The staged crash marker does not match its plan.");
                VerifyCrashMarkerPlanCurrent(plan, attestation, requireFreshMarker: true);
                File.Move(staging, plan.MarkerPath, overwrite: false);
                var result = new StoryCrashSessionMarkerWriteResult(plan.SessionId, plan.MarkerPath,
                    plan.MarkerSize, plan.MarkerSha256);
                _writtenCrashPlans.Add(plan, result);
                _writtenCrashMarkers.Add(result, new WrittenCrashMarkerAttestation(plan, attestation.MarkerBytes));
                return result;
            }
            catch
            {
                CleanupCrashMarkerStaging(staging);
                throw;
            }
        }
    }

    public StoryCrashSessionMarkerRemovalResult CompleteCleanShutdown(
        StoryCrashSessionMarkerWriteResult written,
        bool cleanShutdownAuthorized,
        DateTimeOffset completedUtc)
    {
        ArgumentNullException.ThrowIfNull(written);
        if (!cleanShutdownAuthorized)
            throw new InvalidOperationException("Crash-marker removal requires explicit clean-shutdown authorization.");
        if (completedUtc.Offset != TimeSpan.Zero || completedUtc.Year is < 2000 or > 2100)
            throw new ArgumentOutOfRangeException(nameof(completedUtc), "Use a bounded UTC clean-shutdown timestamp.");
        lock (_mediaGate)
        {
            if (!_writtenCrashMarkers.TryGetValue(written, out var attestation))
                throw new InvalidOperationException("Only the exact crash marker written by this process can be removed.");
            var plan = attestation.Plan;
            if (completedUtc < plan.StartedUtc || written.SessionId != plan.SessionId
                || written.MarkerPath != plan.MarkerPath || written.Size != plan.MarkerSize
                || written.Sha256 != plan.MarkerSha256)
                throw new InvalidOperationException("The clean-shutdown marker evidence is inconsistent.");
            VerifyCrashMarkerPlanCurrent(plan,
                new CrashMarkerPlanAttestation(_identity, attestation.MarkerBytes), requireFreshMarker: false);
            var info = new FileInfo(plan.MarkerPath);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0
                || info.Length != plan.MarkerSize || HashCrashFile(plan.MarkerPath) != plan.MarkerSha256
                || !File.ReadAllBytes(plan.MarkerPath).AsSpan().SequenceEqual(attestation.MarkerBytes))
                throw new InvalidDataException("The active crash marker changed and was retained for review.");
            File.Delete(plan.MarkerPath);
            if (File.Exists(plan.MarkerPath)) throw new IOException("The active crash marker could not be removed.");
            _writtenCrashMarkers.Remove(written);
            return new StoryCrashSessionMarkerRemovalResult(plan.SessionId, plan.MarkerPath, completedUtc);
        }
    }

    private void VerifyCrashMarkerPlanCurrent(
        StoryCrashSessionMarkerPlan plan, CrashMarkerPlanAttestation attestation, bool requireFreshMarker)
    {
        if (attestation.ProjectIdentity != _identity || plan.SessionId == Guid.Empty
            || plan.StartedUtc.Offset != TimeSpan.Zero || plan.MarkerPath != Path.Combine(plan.SessionRoot, "active-session.json")
            || plan.SourcePath != FilePath || plan.MarkerSize != attestation.MarkerBytes.LongLength
            || plan.MarkerSha256 != Convert.ToHexString(SHA256.HashData(attestation.MarkerBytes)))
            throw new InvalidOperationException("The crash-marker plan changed before use.");
        var root = new DirectoryInfo(plan.SessionRoot);
        if (!root.Exists || !root.Name.Equals("Session", StringComparison.OrdinalIgnoreCase)
            || root.Parent == null || !root.Parent.Name.Equals("StoryCanvas", StringComparison.OrdinalIgnoreCase))
            throw new DirectoryNotFoundException("The app-owned StoryCanvas session directory changed.");
        for (DirectoryInfo? item = root; item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Crash-marker writing cannot traverse a symbolic link or reparse point.");
        var source = new FileInfo(FilePath);
        if (!source.Exists || source.Length != plan.SourceSize || HashCrashFile(FilePath) != plan.SourceSha256)
            throw new IOException("The crash-marker source identity changed.");
        if (requireFreshMarker && (File.Exists(plan.MarkerPath) || Directory.Exists(plan.MarkerPath)))
            throw new IOException("The crash-marker target is no longer fresh.");
    }

    private static string HashCrashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void CleanupCrashMarkerStaging(string staging)
    {
        try { if (File.Exists(staging)) File.Delete(staging); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
