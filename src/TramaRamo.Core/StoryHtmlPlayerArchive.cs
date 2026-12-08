using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public sealed record StoryHtmlPlayerArchiveEntry(string RelativePath, long Size, string Sha256);
public sealed record StoryHtmlPlayerArchiveResult(string ArchivePath, long Size, string Sha256,
    string Title, int SlideCount, IReadOnlyList<StoryHtmlPlayerArchiveEntry> Entries);
public sealed record StoryHtmlPlayerArchiveVerification(string ArchivePath, long Size, string Sha256,
    StoryHtmlPlayerVerification Player, IReadOnlyList<StoryHtmlPlayerArchiveEntry> Entries);

public static class StoryHtmlPlayerArchive
{
    private const long MaximumArchiveBytes = 576L * 1024 * 1024;
    private static readonly DateTimeOffset FixedTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Writes one fresh deterministic local ZIP from an independently verified player folder.</summary>
    public static StoryHtmlPlayerArchiveResult WriteFresh(string playerDirectory, string destinationPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var verification = StoryHtmlPlayerVerifier.Verify(playerDirectory);
        var destination = ValidateFreshDestination(destinationPath);
        var parent = Path.GetDirectoryName(destination)!;
        var staging = Path.Combine(parent, "." + Path.GetFileName(destination)
            + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 1024 * 1024, FileOptions.SequentialScan))
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8))
                    foreach (var evidence in verification.Files.OrderBy(file => file.RelativePath, StringComparer.Ordinal))
                    {
                        var bytes = ReadVerifiedMember(verification.Directory, evidence);
                        var entry = archive.CreateEntry(evidence.RelativePath, CompressionLevel.NoCompression);
                        entry.LastWriteTime = FixedTimestamp; entry.ExternalAttributes = 0;
                        using var member = entry.Open(); member.Write(bytes);
                    }
                output.Flush(flushToDisk: true);
            }
            var entries = VerifyPhysicalArchive(staging, verification.Files);
            var size = new FileInfo(staging).Length;
            if (size is < 1 or > MaximumArchiveBytes) throw new IOException("The accessible-player archive exceeds its size boundary.");
            var sha = HashFile(staging);
            var current = StoryHtmlPlayerVerifier.Verify(verification.Directory);
            if (!EqualPlayer(verification, current) || !entries.SequenceEqual(VerifyPhysicalArchive(staging, current.Files)))
                throw new IOException("The verified player source or staged archive changed before commit.");
            _ = ValidateFreshDestination(destination);
            if (new FileInfo(staging).Length != size || HashFile(staging) != sha)
                throw new IOException("The staged accessible-player archive changed before commit.");
            File.Move(staging, destination, overwrite: false);
            return new(destination, size, sha, verification.Title, verification.SlideCount, entries);
        }
        catch
        {
            if (File.Exists(staging)) File.Delete(staging);
            throw;
        }
    }

    /// <summary>Independently verifies one portable player ZIP through an owned temporary extraction.</summary>
    public static StoryHtmlPlayerArchiveVerification Verify(string archivePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        var full = Path.GetFullPath(archivePath); var file = new FileInfo(full);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0
            || !file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || file.Length is < 1 or > MaximumArchiveBytes)
            throw new IOException("Player archive verification requires one bounded local .zip file.");
        var initialSize = file.Length; var initialSha = HashFile(full);
        var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvas-PlayerValidation-" + Guid.NewGuid().ToString("N"));
        RejectReparseAncestors(Path.GetDirectoryName(temporary)!);
        try
        {
            Directory.CreateDirectory(temporary);
            var entries = new List<StoryHtmlPlayerArchiveEntry>();
            using (var archive = ZipFile.OpenRead(full))
            {
                if (archive.Entries.Count is < 6 or > 4102) throw new InvalidDataException("The player archive entry count is invalid.");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string? previous = null; long total = 0;
                foreach (var entry in archive.Entries)
                {
                    if (!SafePath(entry.FullName) || entry.Name.Length == 0 || !seen.Add(entry.FullName)
                        || previous != null && StringComparer.Ordinal.Compare(previous, entry.FullName) >= 0
                        || entry.LastWriteTime.DateTime != FixedTimestamp.DateTime || entry.ExternalAttributes != 0
                        || entry.CompressedLength != entry.Length || entry.Length < 1
                        || total > 512L * 1024 * 1024 - entry.Length)
                        throw new InvalidDataException("A player archive entry has unsafe, duplicate, unordered or noncanonical evidence.");
                    total += entry.Length; previous = entry.FullName;
                    var target = ResolveMember(temporary, entry.FullName); Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    using (var input = entry.Open()) using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write,
                               FileShare.None, 1024 * 1024, FileOptions.SequentialScan))
                    { input.CopyTo(output); output.Flush(flushToDisk: true); }
                    var extracted = new FileInfo(target);
                    if (extracted.Length != entry.Length) throw new IOException("An extracted player member changed while being written.");
                    entries.Add(new(entry.FullName, entry.Length, HashFile(target)));
                }
            }
            var player = StoryHtmlPlayerVerifier.Verify(temporary);
            var expected = player.Files.Select(item => new StoryHtmlPlayerArchiveEntry(item.RelativePath, item.Size, item.Sha256)).ToArray();
            if (!entries.SequenceEqual(expected)) throw new InvalidDataException("The player archive entries and independently verified folder disagree.");
            file.Refresh();
            if (!file.Exists || file.Length != initialSize || HashFile(full) != initialSha)
                throw new IOException("The player archive changed during verification.");
            return new(full, initialSize, initialSha, player, entries.AsReadOnly());
        }
        finally
        {
            if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
        }
    }

    private static string ValidateFreshDestination(string path)
    {
        var full = Path.GetFullPath(path);
        if (!Path.GetExtension(full).Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || full == Path.GetPathRoot(full) || File.Exists(full) || Directory.Exists(full))
            throw new IOException("Choose a new local .zip destination for the accessible player.");
        var parent = Path.GetDirectoryName(full);
        if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent)) throw new DirectoryNotFoundException("The archive parent folder does not exist.");
        RejectReparseAncestors(parent); return full;
    }

    private static byte[] ReadVerifiedMember(string root, StoryHtmlVerifiedFile evidence)
    {
        var path = ResolveMember(root, evidence.RelativePath); var bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != evidence.Size || Convert.ToHexString(SHA256.HashData(bytes)) != evidence.Sha256)
            throw new IOException("A verified player file changed before archive writing.");
        return bytes;
    }

    private static IReadOnlyList<StoryHtmlPlayerArchiveEntry> VerifyPhysicalArchive(string path,
        IReadOnlyList<StoryHtmlVerifiedFile> expected)
    {
        using var archive = ZipFile.OpenRead(path);
        var ordered = expected.OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToArray();
        if (archive.Entries.Count != ordered.Length) throw new IOException("The staged player archive has an unexpected entry count.");
        var result = new List<StoryHtmlPlayerArchiveEntry>(ordered.Length);
        for (var index = 0; index < ordered.Length; index++)
        {
            var entry = archive.Entries[index]; var evidence = ordered[index];
            if (entry.FullName != evidence.RelativePath || entry.LastWriteTime.DateTime != FixedTimestamp.DateTime
                || entry.ExternalAttributes != 0 || entry.CompressedLength != entry.Length || entry.Length != evidence.Size)
                throw new IOException("The staged player archive lost its exact canonical entry evidence.");
            using var input = entry.Open(); using var copy = new MemoryStream(); input.CopyTo(copy); var bytes = copy.ToArray();
            var sha = Convert.ToHexString(SHA256.HashData(bytes));
            if (sha != evidence.Sha256) throw new IOException("A staged player archive member changed exact bytes.");
            result.Add(new(entry.FullName, entry.Length, sha));
        }
        return result.AsReadOnly();
    }

    private static bool EqualPlayer(StoryHtmlPlayerVerification left, StoryHtmlPlayerVerification right) =>
        left.Directory == right.Directory && left.Title == right.Title && left.SlideCount == right.SlideCount
        && left.RuntimeSha256 == right.RuntimeSha256 && left.Files.SequenceEqual(right.Files);

    private static bool SafePath(string value) => value.Length is >= 1 and <= 128 && !value.StartsWith('/')
        && !value.Contains('\\') && !value.Contains(':') && !value.Any(char.IsControl)
        && value.Split('/').All(segment => segment.Length > 0 && segment is not "." and not "..");

    private static string ResolveMember(string root, string relative)
    {
        if (!SafePath(relative)) throw new InvalidDataException("A player archive member path is unsafe.");
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var result = Path.GetFullPath(Path.Combine(fullRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!result.StartsWith(fullRoot + Path.DirectorySeparatorChar, comparison)) throw new InvalidDataException("A player archive member escapes its root.");
        return result;
    }

    private static void RejectReparseAncestors(string path)
    {
        for (DirectoryInfo? current = new(Path.GetFullPath(path)); current != null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Player archive work cannot traverse a symbolic link or reparse point.");
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream));
    }
}
