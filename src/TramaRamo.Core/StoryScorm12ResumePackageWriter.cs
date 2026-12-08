using System.IO.Compression;
using System.Text;

namespace TramaRamo.Core;

public static partial class StoryScorm12Packaging
{
    /// <summary>
    /// Writes one deterministic fresh local archive from the exact current
    /// resume SCO plan and manifest. It does not launch, upload or publish the
    /// course and is not claimed as a conformant PIF before schema/LMS tests.
    /// </summary>
    public static StoryScorm12PackageWriteResult WriteResumeArchive(
        StoryScorm12PackagePlan plan, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var manifest = RenderResumeManifest(plan);
        var destination = ValidateFreshArchiveDestination(destinationPath, plan.SourceDirectory);
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(destination)
            + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (File.Exists(staging) || Directory.Exists(staging))
                throw new IOException("The owned resume SCO archive staging path already exists.");
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 1024 * 1024, FileOptions.SequentialScan))
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true,
                    entryNameEncoding: Encoding.UTF8))
                {
                    WritePackageEntry(archive, "imsmanifest.xml", manifest.GetUtf8Bytes());
                    foreach (var file in plan.Files)
                        WritePackageEntry(archive, file.RelativePath, ReadVerifiedSourceFile(plan, file));
                }
                output.Flush(flushToDisk: true);
            }

            var entries = VerifyStagedArchive(staging, plan, manifest);
            var size = new FileInfo(staging).Length;
            var sha = HashScormFile(staging);
            var currentManifest = RenderResumeManifest(plan);
            if (currentManifest.Utf8Size != manifest.Utf8Size || currentManifest.Sha256 != manifest.Sha256
                || !currentManifest.GetUtf8Bytes().AsSpan().SequenceEqual(manifest.GetUtf8Bytes()))
                throw new InvalidDataException("The attested resume SCO manifest changed while writing the archive.");
            _ = ValidateFreshArchiveDestination(destination, plan.SourceDirectory);
            if (new FileInfo(staging).Length != size || HashScormFile(staging) != sha)
                throw new InvalidDataException("The staged resume SCO archive changed before commit.");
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
}
