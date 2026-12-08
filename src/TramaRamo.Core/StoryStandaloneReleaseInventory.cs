using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TramaRamo.Core;

public sealed record StoryStandaloneReleaseFile(string RelativePath, long Size, string Sha256);

public sealed record StoryStandaloneReleaseInventory(
    string SourceDirectory,
    string ProductName,
    string ProductVersion,
    string EntryPoint,
    int FileCount,
    long TotalBytes,
    string InventorySha256,
    IReadOnlyList<StoryStandaloneReleaseFile> Files);

public static partial class StoryStandaloneRelease
{
    private sealed record ReleaseInventoryAttestation;
    private static readonly ConditionalWeakTable<StoryStandaloneReleaseInventory, ReleaseInventoryAttestation> Inventories = new();
    private static readonly Regex VersionPattern = new("\\A(?:0|[1-9][0-9]{0,4})\\.(?:0|[1-9][0-9]{0,4})\\.(?:0|[1-9][0-9]{0,4})\\z", RegexOptions.CultureInvariant);
    private const int MaximumFiles = 1024;
    private const int MaximumDirectories = 2048;
    private const long MaximumFileBytes = 256L * 1024 * 1024;
    private const long MaximumTotalBytes = 1024L * 1024 * 1024;

    /// <summary>
    /// Captures a deterministic, read-only inventory of one already-published
    /// TramaRamo application folder. It does not build, sign or install it.
    /// </summary>
    public static StoryStandaloneReleaseInventory CaptureInventory(string sourceDirectory, string productVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(productVersion);
        if (!VersionPattern.IsMatch(productVersion))
            throw new ArgumentException("Use a three-component numeric product version without leading zeroes.", nameof(productVersion));

        var root = Path.GetFullPath(sourceDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (root == Path.GetPathRoot(root) || !Directory.Exists(root))
            throw new DirectoryNotFoundException("The release source must be an existing non-root directory.");
        EnsureRealPath(root);

        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        var discovered = new List<(string RelativePath, string FullPath, long Size, long LastWriteTicks)>();
        var casePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directoryCount = 0;
        long totalBytes = 0;

        while (pending.Count != 0)
        {
            var directory = pending.Pop();
            directory.Refresh();
            if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Release inventory cannot traverse a symbolic link or reparse point.");
            if (++directoryCount > MaximumDirectories)
                throw new NotSupportedException("The release directory count exceeds the supported limit.");

            FileSystemInfo[] children;
            try { children = directory.GetFileSystemInfos(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { throw new IOException("The release directory cannot be read completely.", error); }

            foreach (var child in children)
            {
                child.Refresh();
                if ((child.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Release inventory cannot contain symbolic links or reparse points.");
                if (child is DirectoryInfo nested)
                {
                    pending.Push(nested);
                    continue;
                }
                if (child is not FileInfo file)
                    throw new IOException("Release inventory contains an unsupported filesystem entry.");
                var relative = Path.GetRelativePath(root, file.FullName).Replace(Path.DirectorySeparatorChar, '/');
                ValidateRelativePath(relative);
                if (!casePaths.Add(relative))
                    throw new InvalidDataException("Release inventory contains case-colliding paths.");
                if (file.Length < 0 || file.Length > MaximumFileBytes || totalBytes > MaximumTotalBytes - file.Length)
                    throw new NotSupportedException("The release payload exceeds the supported size limit.");
                totalBytes += file.Length;
                discovered.Add((relative, file.FullName, file.Length, file.LastWriteTimeUtc.Ticks));
                if (discovered.Count > MaximumFiles)
                    throw new NotSupportedException("The release file count exceeds the supported limit.");
            }
        }

        if (discovered.Count == 0 || !discovered.Any(item => item.RelativePath.Equals(StoryProductNames.Executable, StringComparison.Ordinal)))
            throw new InvalidDataException($"The release payload must contain the exact root {StoryProductNames.Executable} entry point.");

        var files = new List<StoryStandaloneReleaseFile>(discovered.Count);
        foreach (var item in discovered.OrderBy(item => item.RelativePath, StringComparer.Ordinal))
        {
            byte[] hash;
            using (var stream = new FileStream(item.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
            {
                if (stream.Length != item.Size) throw new IOException("A release file changed during inventory.");
                hash = SHA256.HashData(stream);
            }
            var current = new FileInfo(item.FullPath);
            current.Refresh();
            if (!current.Exists || (current.Attributes & FileAttributes.ReparsePoint) != 0
                || current.Length != item.Size || current.LastWriteTimeUtc.Ticks != item.LastWriteTicks)
                throw new IOException("A release file changed during inventory.");
            files.Add(new StoryStandaloneReleaseFile(item.RelativePath, item.Size, Convert.ToHexString(hash)));
        }

        EnsureRealPath(root);
        var digest = ComputeInventoryDigest(files);
        var inventory = new StoryStandaloneReleaseInventory(root, StoryProductNames.DisplayName, productVersion, StoryProductNames.Executable,
            files.Count, totalBytes, digest, files.AsReadOnly());
        Inventories.Add(inventory, new ReleaseInventoryAttestation());
        return inventory;
    }

    /// <summary>Reacquires and exactly compares a process-attested inventory.</summary>
    public static StoryStandaloneReleaseInventory VerifyCurrentInventory(StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        if (!Inventories.TryGetValue(inventory, out _))
            throw new InvalidOperationException("The release inventory was not created by this process.");
        var current = CaptureInventory(inventory.SourceDirectory, inventory.ProductVersion);
        if (current.ProductName != inventory.ProductName || current.EntryPoint != inventory.EntryPoint
            || current.FileCount != inventory.FileCount || current.TotalBytes != inventory.TotalBytes
            || current.InventorySha256 != inventory.InventorySha256
            || !current.Files.SequenceEqual(inventory.Files))
            throw new IOException("The release payload changed after inventory.");
        return current;
    }

    private static string ComputeInventoryDigest(IReadOnlyList<StoryStandaloneReleaseFile> files)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> number = stackalloc byte[8];
        foreach (var file in files)
        {
            var pathBytes = Encoding.UTF8.GetBytes(file.RelativePath);
            BinaryPrimitives.WriteInt32LittleEndian(number[..4], pathBytes.Length);
            hash.AppendData(number[..4]);
            hash.AppendData(pathBytes);
            BinaryPrimitives.WriteInt64LittleEndian(number, file.Size);
            hash.AppendData(number);
            hash.AppendData(Convert.FromHexString(file.Sha256));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void ValidateRelativePath(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 240 || value.StartsWith('/') || value.Contains('\\')
            || value.Contains(':') || value.Any(char.IsControl))
            throw new InvalidDataException("Release inventory contains an unsafe path.");
        var segments = value.Split('/');
        if (segments.Length > 8 || segments.Any(segment => segment.Length is 0 or > 120 || segment is "." or ".."))
            throw new InvalidDataException("Release inventory contains an unsafe path.");
    }

    private static void EnsureRealPath(string path)
    {
        for (DirectoryInfo? item = new(path); item != null; item = item.Parent)
        {
            item.Refresh();
            if (!item.Exists || (item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Release inventory cannot traverse a symbolic link or reparse point.");
        }
    }
}
