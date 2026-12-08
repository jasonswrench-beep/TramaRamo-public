using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryRecoveryPreferenceReadResult(
    string PreferencePath,
    bool Exists,
    bool IsValid,
    bool RememberChoice,
    bool AutomaticSnapshots,
    string Diagnostic);

public sealed record StoryRecoveryPreferenceWriteResult(
    string PreferencePath,
    long Size,
    string Sha256,
    bool RememberChoice,
    bool AutomaticSnapshots);

public static class StoryRecoveryPreferenceStore
{
    private const string PreferenceFileName = "recovery-preferences.json";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static StoryRecoveryPreferenceReadResult Read(string storyCanvasApplicationDataDirectory)
    {
        var directory = ValidateApplicationDataDirectory(storyCanvasApplicationDataDirectory, allowMissing: true);
        var path = Path.Combine(directory, PreferenceFileName);
        if (!Directory.Exists(directory) || !File.Exists(path))
            return new StoryRecoveryPreferenceReadResult(path, false, true, false, false, "No saved recovery preference.");
        try
        {
            var file = new FileInfo(path);
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 1 or > 4096)
                throw new InvalidDataException("The saved recovery preference is outside its file boundary.");
            var bytes = File.ReadAllBytes(path);
            if (bytes.LongLength != file.Length || bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
                throw new InvalidDataException("The saved recovery preference changed or has a UTF-8 byte-order mark.");
            _ = StrictUtf8.GetString(bytes);
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 4
            });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("The saved recovery preference is not an object.");
            var properties = root.EnumerateObject().Select(item => item.Name).ToArray();
            if (properties.Length != 3
                || !new HashSet<string>(properties, StringComparer.Ordinal)
                    .SetEquals(["schema", "rememberChoice", "automaticSnapshots"])
                || root.GetProperty("schema").GetString() != "storycanvas-recovery-preferences-v1"
                || root.GetProperty("rememberChoice").ValueKind is not JsonValueKind.True and not JsonValueKind.False
                || root.GetProperty("automaticSnapshots").ValueKind is not JsonValueKind.True and not JsonValueKind.False)
                throw new InvalidDataException("The saved recovery preference has an unsupported schema or property set.");
            var remember = root.GetProperty("rememberChoice").GetBoolean();
            var automatic = root.GetProperty("automaticSnapshots").GetBoolean();
            if (!remember && automatic)
                throw new InvalidDataException("Automatic snapshots cannot persist without an explicit remembered choice.");
            return new StoryRecoveryPreferenceReadResult(path, true, true, remember, automatic, "Saved recovery preference loaded.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or InvalidDataException or DecoderFallbackException or JsonException)
        {
            return new StoryRecoveryPreferenceReadResult(path, true, false, false, false,
                "Saved recovery preference ignored: " + exception.Message);
        }
    }

    public static StoryRecoveryPreferenceWriteResult Write(
        string storyCanvasApplicationDataDirectory,
        bool rememberChoice,
        bool automaticSnapshots)
    {
        if (!rememberChoice) automaticSnapshots = false;
        var directory = ValidateApplicationDataDirectory(storyCanvasApplicationDataDirectory, allowMissing: true);
        var createdDirectory = false;
        if (!Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
            createdDirectory = true;
        }
        var path = Path.Combine(directory, PreferenceFileName);
        var staging = Path.Combine(directory, "." + PreferenceFileName + ".storycanvas-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if ((new DirectoryInfo(directory).Attributes & FileAttributes.ReparsePoint) != 0
                || File.Exists(staging) || Directory.Exists(staging) || Directory.Exists(path))
                throw new IOException("The recovery preference destination is unsafe.");
            if (File.Exists(path) && (new FileInfo(path).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The recovery preference destination is a symbolic link or reparse point.");
            var bytes = StrictUtf8.GetBytes(JsonSerializer.Serialize(new
            {
                schema = "storycanvas-recovery-preferences-v1",
                rememberChoice,
                automaticSnapshots
            }));
            using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.SequentialScan))
            {
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(staging, path, overwrite: true);
            var read = Read(directory);
            if (!read.IsValid || !read.Exists || read.RememberChoice != rememberChoice
                || read.AutomaticSnapshots != automaticSnapshots)
                throw new IOException("The saved recovery preference did not verify after commit.");
            return new StoryRecoveryPreferenceWriteResult(path, bytes.LongLength,
                Convert.ToHexString(SHA256.HashData(bytes)), rememberChoice, automaticSnapshots);
        }
        catch
        {
            try { if (File.Exists(staging)) File.Delete(staging); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            try
            {
                if (createdDirectory && Directory.Exists(directory)
                    && !Directory.EnumerateFileSystemEntries(directory).Any())
                    Directory.Delete(directory);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    private static string ValidateApplicationDataDirectory(string value, bool allowMissing)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var directory = Path.GetFullPath(value)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(directory);
        if (!Path.GetFileName(directory).Equals("StoryCanvas", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent)
            || File.Exists(directory) || !allowMissing && !Directory.Exists(directory))
            throw new IOException("Recovery preferences require the app-owned StoryCanvas application-data directory.");
        for (DirectoryInfo? item = new(parent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Recovery preferences cannot traverse a symbolic link or reparse point.");
        if (Directory.Exists(directory)
            && (new DirectoryInfo(directory).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The StoryCanvas application-data directory is a symbolic link or reparse point.");
        return directory;
    }
}
