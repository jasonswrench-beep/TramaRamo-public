using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryNewProjectOptions
{
    public string Title { get; init; } = "Untitled course";
    public string Author { get; init; } = "";
    public string SceneName { get; init; } = "Scene 1";
    public string SlideName { get; init; } = "Slide 1";
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 720;

    public void Validate()
    {
        foreach (var (label, value, required) in new[] { ("Course title", Title, true), ("Author", Author, false), ("Scene name", SceneName, true), ("Slide name", SlideName, true) })
        {
            ArgumentNullException.ThrowIfNull(value);
            System.Xml.XmlConvert.VerifyXmlChars(value);
            if (value.Trim().Length > 255 || value.Any(char.IsControl) || required && string.IsNullOrWhiteSpace(value))
                throw new ArgumentException(label + " must contain " + (required ? "1 to 255" : "up to 255") + " characters without control characters.");
        }
        if (Width is < 100 or > 4096 || Height is < 100 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(Width), "Use whole-pixel slide dimensions from 100 to 4096.");
    }
}

public sealed partial class StoryProject
{
    /// <summary>Creates a new empty .story file atomically. An existing destination is never replaced.</summary>
    public static StoryProject CreateNew(string destination, StoryNewProjectOptions options)
    {
        ArgumentNullException.ThrowIfNull(options); options.Validate();
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        var path = Path.GetFullPath(destination);
        if (!Path.GetExtension(path).Equals(".story", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Choose a .story filename.", nameof(destination));
        var directory = Path.GetDirectoryName(path)!;
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException("Choose an existing folder for the new course.");
        if (File.Exists(path) || Directory.Exists(path)) throw new IOException("That destination already exists. Choose a new filename.");
        var entries = NewProjectParts(options);
        var temporary = Path.Combine(directory, ".storycanvas-new-" + Guid.NewGuid().ToString("N") + ".tmp");
        var created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true, Encoding.UTF8))
                    foreach (var pair in entries.OrderBy(p => p.Key, StringComparer.Ordinal))
                    { using var output = zip.CreateEntry(pair.Key, CompressionLevel.Optimal).Open(); output.Write(pair.Value); }
                stream.Flush(true);
            }
            var check = Open(temporary);
            if (check.Slides.Count != 1 || check.Scenes.Count(s => !s.IsQuestionBank) != 1 || check.Slides[0].Objects.Count != 0
                || check.CanvasWidth != options.Width || check.CanvasHeight != options.Height || !check.CanCreateScene())
                throw new InvalidDataException("The new course failed its structure check.");
            File.Move(temporary, path, false);
            return Open(path);
        }
        finally
        {
            if (created) try { File.Delete(temporary); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
