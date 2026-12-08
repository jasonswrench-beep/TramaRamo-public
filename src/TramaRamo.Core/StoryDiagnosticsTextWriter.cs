using System.Security.Cryptography;

namespace TramaRamo.Core;

public sealed record StoryDiagnosticsTextWriteResult(string DestinationPath, long Size,
    string Sha256, string ReportEvidenceSha256);

public static class StoryDiagnosticsTextWriter
{
    public static StoryDiagnosticsTextWriteResult WriteFresh(StoryDiagnosticsTextDocument document,
        string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var bytes = StoryDiagnosticsTextRenderer.GetAttestedBytes(document);
        var destination = ValidateFreshDestination(destinationPath);
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(destination)
            + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (File.Exists(staging) || Directory.Exists(staging))
                throw new IOException("The owned diagnostics staging path already exists.");
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes); output.Flush(flushToDisk: true);
            }
            var stagedSize = new FileInfo(staging).Length;
            var stagedSha = HashFile(staging);
            if (stagedSize != document.Utf8Size || stagedSha != document.Utf8Sha256
                || !File.ReadAllBytes(staging).AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("The staged diagnostics text does not match its attested bytes.");
            _ = StoryDiagnosticsTextRenderer.GetAttestedBytes(document);
            _ = ValidateFreshDestination(destination);
            if (new FileInfo(staging).Length != document.Utf8Size || HashFile(staging) != document.Utf8Sha256
                || !File.ReadAllBytes(staging).AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("The staged diagnostics text changed before commit.");
            File.Move(staging, destination, overwrite: false);
            return new StoryDiagnosticsTextWriteResult(destination, stagedSize, stagedSha,
                document.ReportEvidenceSha256);
        }
        catch
        {
            CleanupStaging(staging); throw;
        }
    }

    private static string ValidateFreshDestination(string destinationPath)
    {
        var destination = Path.GetFullPath(destinationPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var leaf = Path.GetFileName(destination);
        if (!Path.GetExtension(destination).Equals(".txt", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(leaf) || leaf.Length > 240 || leaf != leaf.Trim()
            || leaf.Any(char.IsControl)
            || destination.Equals(Path.GetPathRoot(destination), comparison)
            || File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("Diagnostics export requires a new .txt destination.");
        var parent = Path.GetDirectoryName(destination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The diagnostics destination directory does not exist.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Diagnostics export cannot traverse a symbolic link or reparse point.");
        return destination;
    }

    private static string HashFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void CleanupStaging(string staging)
    {
        try { if (File.Exists(staging)) File.Delete(staging); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
