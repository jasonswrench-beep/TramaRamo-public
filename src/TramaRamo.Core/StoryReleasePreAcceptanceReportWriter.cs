using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace TramaRamo.Core;

public sealed record StoryReleasePreAcceptanceReportWriteResult(
    string DestinationPath,
    long Size,
    string Sha256,
    string SourceReportSha256);

public static partial class StoryStandaloneRelease
{
    private sealed record PreAcceptanceWriteAttestation(StoryReleasePreAcceptanceReport Report);
    private static readonly ConditionalWeakTable<StoryReleasePreAcceptanceReportWriteResult, PreAcceptanceWriteAttestation> PreAcceptanceWrites = new();

    /// <summary>Writes one exact current blocked pre-acceptance report to a new local JSON file.</summary>
    public static StoryReleasePreAcceptanceReportWriteResult WriteFreshPreAcceptanceReport(
        StoryReleasePreAcceptanceReport report,
        string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var source = GetAttestedPreAcceptanceReportBytes(report);
        var destination = ValidateFreshPreAcceptanceDestination(destinationPath, source.PayloadDirectory);
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(destination)
            + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (File.Exists(staging) || Directory.Exists(staging))
                throw new IOException("The owned pre-acceptance staging path already exists.");
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(source.Bytes);
                output.Flush(flushToDisk: true);
            }
            VerifyPreAcceptanceFile(staging, report, source.Bytes);
            _ = GetAttestedPreAcceptanceReportBytes(report);
            _ = ValidateFreshPreAcceptanceDestination(destination, source.PayloadDirectory);
            VerifyPreAcceptanceFile(staging, report, source.Bytes);
            File.Move(staging, destination, overwrite: false);
            VerifyPreAcceptanceFile(destination, report, source.Bytes);
            var result = new StoryReleasePreAcceptanceReportWriteResult(destination, report.Utf8ByteCount,
                report.Utf8Sha256, report.Utf8Sha256);
            PreAcceptanceWrites.Add(result, new PreAcceptanceWriteAttestation(report));
            return result;
        }
        catch
        {
            CleanupPreAcceptanceStaging(staging);
            throw;
        }
    }

    public static StoryReleasePreAcceptanceReportWriteResult VerifyCurrentPreAcceptanceReportWrite(
        StoryReleasePreAcceptanceReportWriteResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!PreAcceptanceWrites.TryGetValue(result, out var attestation))
            throw new InvalidOperationException("The pre-acceptance report result was not written by this process.");
        var source = GetAttestedPreAcceptanceReportBytes(attestation.Report);
        if (result.Size != attestation.Report.Utf8ByteCount || result.Sha256 != attestation.Report.Utf8Sha256
            || result.SourceReportSha256 != attestation.Report.Utf8Sha256)
            throw new IOException("The pre-acceptance write result does not match its source report.");
        var destination = Path.GetFullPath(result.DestinationPath);
        var payloadPrefix = source.PayloadDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (destination.StartsWith(payloadPrefix, comparison) || destination.Equals(source.PayloadDirectory, comparison))
            throw new IOException("The pre-acceptance report cannot be inside the release payload.");
        VerifyPreAcceptanceFile(destination, attestation.Report, source.Bytes);
        return result;
    }

    private static string ValidateFreshPreAcceptanceDestination(string destinationPath, string payloadDirectory)
    {
        var destination = Path.GetFullPath(destinationPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var payloadPrefix = payloadDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var leaf = Path.GetFileName(destination);
        if (!Path.GetExtension(destination).Equals(".json", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(leaf) || leaf.Length > 240 || leaf != leaf.Trim() || leaf.Any(char.IsControl)
            || destination.Equals(Path.GetPathRoot(destination), comparison)
            || destination.StartsWith(payloadPrefix, comparison) || destination.Equals(payloadDirectory, comparison)
            || File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("Pre-acceptance export requires a new .json destination outside the release payload.");
        var parent = Path.GetDirectoryName(destination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The pre-acceptance destination directory does not exist.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Pre-acceptance export cannot traverse a symbolic link or reparse point.");
        return destination;
    }

    private static void VerifyPreAcceptanceFile(string path, StoryReleasePreAcceptanceReport report, byte[] expectedBytes)
    {
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length != report.Utf8ByteCount)
            throw new IOException("The pre-acceptance report file is missing, linked or has the wrong size.");
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            bytes = SHA256.HashData(stream);
        if (Convert.ToHexString(bytes) != report.Utf8Sha256 || !File.ReadAllBytes(path).AsSpan().SequenceEqual(expectedBytes))
            throw new IOException("The pre-acceptance report file does not match its exact attested bytes.");
    }

    private static void CleanupPreAcceptanceStaging(string staging)
    {
        try { if (File.Exists(staging)) File.Delete(staging); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
