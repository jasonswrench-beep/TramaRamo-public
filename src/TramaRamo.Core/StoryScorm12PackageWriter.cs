using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryScorm12PackageEntry(string RelativePath, long Size, string Sha256);

public sealed record StoryScorm12PackageWriteResult(
    string DestinationPath,
    long Size,
    string Sha256,
    long ManifestSize,
    string ManifestSha256,
    IReadOnlyList<StoryScorm12PackageEntry> Entries);

public static partial class StoryScorm12Packaging
{
    private static readonly DateTimeOffset PackageEntryTimestamp =
        new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Writes a deterministic local archive containing the exact attested
    /// manifest and verified static files. This no-runtime asset archive is
    /// not claimed to be a conformant PIF until the named local schemas and
    /// independent SCORM validation are present.
    /// </summary>
    public static StoryScorm12PackageWriteResult WriteStaticAssetArchive(
        StoryScorm12PackagePlan plan, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var manifest = RenderManifest(plan);
        var destination = ValidateFreshArchiveDestination(destinationPath, plan.SourceDirectory);
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(destination)
            + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (File.Exists(staging) || Directory.Exists(staging))
                throw new IOException("The owned SCORM archive staging path already exists.");
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 1024 * 1024, FileOptions.SequentialScan))
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true,
                    entryNameEncoding: Encoding.UTF8))
                {
                    WritePackageEntry(archive, "imsmanifest.xml", manifest.GetUtf8Bytes());
                    foreach (var file in plan.Files)
                    {
                        var bytes = ReadVerifiedSourceFile(plan, file);
                        WritePackageEntry(archive, file.RelativePath, bytes);
                    }
                }
                output.Flush(flushToDisk: true);
            }

            var entries = VerifyStagedArchive(staging, plan, manifest);
            var size = new FileInfo(staging).Length;
            var sha = HashScormFile(staging);

            var currentManifest = RenderManifest(plan);
            if (currentManifest.Utf8Size != manifest.Utf8Size
                || currentManifest.Sha256 != manifest.Sha256
                || !currentManifest.GetUtf8Bytes().AsSpan().SequenceEqual(manifest.GetUtf8Bytes()))
                throw new InvalidDataException("The attested SCORM manifest changed while writing the archive.");
            _ = ValidateFreshArchiveDestination(destination, plan.SourceDirectory);
            if (new FileInfo(staging).Length != size || HashScormFile(staging) != sha)
                throw new InvalidDataException("The staged SCORM archive changed before commit.");

            File.Move(staging, destination, overwrite: false);
            return new StoryScorm12PackageWriteResult(destination, size, sha,
                manifest.Utf8Size, manifest.Sha256, entries);
        }
        catch
        {
            CleanupScormStaging(staging);
            throw;
        }
    }

    private static void WritePackageEntry(ZipArchive archive, string relativePath, byte[] bytes)
    {
        var entry = archive.CreateEntry(relativePath, CompressionLevel.NoCompression);
        entry.LastWriteTime = PackageEntryTimestamp;
        entry.ExternalAttributes = 0;
        using var output = entry.Open();
        output.Write(bytes);
    }

    private static byte[] ReadVerifiedSourceFile(StoryScorm12PackagePlan plan,
        StoryScorm12PackageFile expected)
    {
        if (!IsSafePackagePath(expected.RelativePath))
            throw new InvalidDataException("The SCORM package contains an unsafe source path.");
        var path = Path.Combine(plan.SourceDirectory,
            expected.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        var file = new FileInfo(path);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0
            || file.Length != expected.Size)
            throw new IOException("A verified SCORM source file changed before archive writing.");
        byte[] bytes;
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.SequentialScan))
        {
            if (input.Length != expected.Size || expected.Size > int.MaxValue)
                throw new IOException("A verified SCORM source file changed before archive writing.");
            bytes = new byte[checked((int)expected.Size)];
            input.ReadExactly(bytes);
            if (input.Position != input.Length)
                throw new IOException("A verified SCORM source file changed while it was read.");
        }
        if (bytes.LongLength != expected.Size
            || Convert.ToHexString(SHA256.HashData(bytes)) != expected.Sha256)
            throw new IOException("A verified SCORM source file no longer matches its attested bytes.");
        return bytes;
    }

    private static IReadOnlyList<StoryScorm12PackageEntry> VerifyStagedArchive(string staging,
        StoryScorm12PackagePlan plan, StoryScorm12Manifest manifest)
    {
        var expected = new[]
            {
                new StoryScorm12PackageEntry("imsmanifest.xml", manifest.Utf8Size, manifest.Sha256)
            }
            .Concat(plan.Files.Select(file =>
                new StoryScorm12PackageEntry(file.RelativePath, file.Size, file.Sha256)))
            .ToArray();
        using var archive = ZipFile.OpenRead(staging);
        if (archive.Entries.Count != expected.Length
            || !archive.Entries.Select(entry => entry.FullName)
                .SequenceEqual(expected.Select(entry => entry.RelativePath)))
            throw new InvalidDataException("The staged SCORM archive lost its deterministic entry inventory.");
        for (var index = 0; index < expected.Length; index++)
        {
            var actual = archive.Entries[index];
            var item = expected[index];
            if (actual.Name.Length == 0 || actual.LastWriteTime.DateTime != PackageEntryTimestamp.DateTime
                || actual.ExternalAttributes != 0 || actual.Length != item.Size)
                throw new InvalidDataException("A staged SCORM archive entry lost fixed metadata or size evidence.");
            using var input = actual.Open();
            var sha = Convert.ToHexString(SHA256.HashData(input));
            if (sha != item.Sha256)
                throw new InvalidDataException("A staged SCORM archive entry does not match its attested bytes.");
        }
        return Array.AsReadOnly(expected);
    }

    private static string ValidateFreshArchiveDestination(string destinationPath, string sourceDirectory)
    {
        var destination = Path.GetFullPath(destinationPath);
        var root = Path.GetPathRoot(destination);
        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var leaf = Path.GetFileName(destination);
        if (!Path.GetExtension(destination).Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(leaf) || leaf.Length > 240 || leaf != leaf.Trim()
            || leaf.Any(char.IsControl) || destination.Equals(root, comparison)
            || File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("SCORM archive writing requires a new local .zip destination.");
        var parent = Path.GetDirectoryName(destination);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("The SCORM archive destination directory does not exist.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("SCORM archive writing cannot traverse a symbolic link or reparse point.");
        var source = Path.GetFullPath(sourceDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var relative = Path.GetRelativePath(source, destination);
        if (!relative.StartsWith(".." + Path.DirectorySeparatorChar, comparison)
            && relative != ".." && !Path.IsPathRooted(relative))
            throw new IOException("The SCORM archive destination must be outside its verified source folder.");
        return destination;
    }

    private static string HashScormFile(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            1024 * 1024, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    private static void CleanupScormStaging(string staging)
    {
        try { if (File.Exists(staging)) File.Delete(staging); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
