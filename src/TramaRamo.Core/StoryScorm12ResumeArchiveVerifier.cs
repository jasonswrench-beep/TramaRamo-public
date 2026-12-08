using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace TramaRamo.Core;

public sealed record StoryScorm12ResumeArchiveVerification(
    string ArchivePath,
    long ArchiveSize,
    string ArchiveSha256,
    long ManifestSize,
    string ManifestSha256,
    StoryScorm12ResumeOutputVerification Runtime,
    IReadOnlyList<StoryScorm12PackageEntry> Entries);

public static partial class StoryScorm12Packaging
{
    /// <summary>
    /// Independently preflights one local resume SCO archive through an owned
    /// disposable extraction. It changes no archive or source output, executes
    /// nothing and makes no schema-conformance claim.
    /// </summary>
    public static StoryScorm12ResumeArchiveVerification VerifyResumeArchive(string archivePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        var full = Path.GetFullPath(archivePath);
        var file = new FileInfo(full);
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0
            || !file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || file.Length is < 1 or > 576L * 1024 * 1024)
            throw new IOException("Resume archive preflight requires one bounded local .zip file.");
        var initialSize = file.Length;
        var initialSha = HashScormFile(full);
        var temporary = Path.Combine(Path.GetTempPath(),
            "StoryCanvas-ScormValidation-" + Guid.NewGuid().ToString("N"));
        for (DirectoryInfo? item = new(Path.GetDirectoryName(temporary)!); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Resume archive preflight cannot traverse a symbolic link or reparse point.");
        byte[] manifestBytes;
        IReadOnlyList<StoryScorm12PackageEntry> entries;
        try
        {
            if (Directory.Exists(temporary) || File.Exists(temporary))
                throw new IOException("The owned archive-validation directory already exists.");
            Directory.CreateDirectory(temporary);
            using (var archive = ZipFile.OpenRead(full))
            {
                if (archive.Entries.Count is < 9 or > 4105
                    || archive.Entries[0].FullName != "imsmanifest.xml")
                    throw new InvalidDataException("The resume archive has an invalid entry count or manifest position.");
                var casePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var evidence = new List<StoryScorm12PackageEntry>(archive.Entries.Count);
                long total = 0;
                manifestBytes = Array.Empty<byte>();
                foreach (var entry in archive.Entries)
                {
                    if (!IsSafePackagePath(entry.FullName) || entry.Name.Length == 0
                        || !casePaths.Add(entry.FullName)
                        || entry.LastWriteTime.DateTime != PackageEntryTimestamp.DateTime
                        || entry.ExternalAttributes != 0 || entry.CompressedLength != entry.Length)
                        throw new InvalidDataException("A resume archive entry has an unsafe path, collision or noncanonical metadata.");
                    var limit = entry.FullName == "imsmanifest.xml" ? 1024L * 1024
                        : entry.FullName.StartsWith("assets/", StringComparison.Ordinal) ? 64L * 1024 * 1024
                        : entry.FullName.EndsWith(".json", StringComparison.Ordinal) ? 64L * 1024 * 1024
                        : entry.FullName == "index.html" ? 128L * 1024 * 1024 : 1024L * 1024;
                    if (entry.Length < 1 || entry.Length > limit || total > 576L * 1024 * 1024 - entry.Length)
                        throw new InvalidDataException("A resume archive entry exceeds its file or aggregate boundary.");
                    total += entry.Length;
                    using var input = entry.Open();
                    if (entry.FullName == "imsmanifest.xml")
                    {
                        if (entry.Length > int.MaxValue) throw new InvalidDataException("The resume manifest is too large.");
                        manifestBytes = new byte[checked((int)entry.Length)];
                        input.ReadExactly(manifestBytes);
                        if (input.ReadByte() != -1) throw new IOException("The resume manifest changed while it was read.");
                        evidence.Add(new StoryScorm12PackageEntry(entry.FullName, entry.Length,
                            Convert.ToHexString(SHA256.HashData(manifestBytes))));
                        continue;
                    }
                    var destination = Path.Combine(temporary,
                        entry.FullName.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, 1024 * 1024, FileOptions.SequentialScan))
                    {
                        input.CopyTo(output);
                        output.Flush(flushToDisk: true);
                    }
                    var extracted = new FileInfo(destination);
                    if (extracted.Length != entry.Length)
                        throw new IOException("A resume archive entry changed while it was extracted.");
                    evidence.Add(new StoryScorm12PackageEntry(entry.FullName, entry.Length,
                        HashScormFile(destination)));
                }
                entries = evidence.AsReadOnly();
            }

            var runtime = VerifyResumeOutput(temporary);
            if (!entries.Skip(1).SequenceEqual(runtime.Files.Select(fileItem =>
                    new StoryScorm12PackageEntry(fileItem.RelativePath, fileItem.Size, fileItem.Sha256))))
                throw new InvalidDataException("The resume archive entries and independently verified runtime disagree.");
            VerifyResumeArchiveManifest(manifestBytes, runtime);
            file.Refresh();
            if (!file.Exists || file.Length != initialSize || HashScormFile(full) != initialSha)
                throw new IOException("The resume archive changed during preflight.");
            return new StoryScorm12ResumeArchiveVerification(full, initialSize, initialSha,
                manifestBytes.LongLength, Convert.ToHexString(SHA256.HashData(manifestBytes)), runtime, entries);
        }
        finally
        {
            CleanupScoDirectory(temporary);
        }
    }

    private static void VerifyResumeArchiveManifest(byte[] bytes,
        StoryScorm12ResumeOutputVerification runtime)
    {
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The resume archive manifest must be no-BOM UTF-8.");
        XDocument document;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 1024 * 1024,
                IgnoreComments = false,
                IgnoreProcessingInstructions = false
            });
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException("The resume archive manifest is not bounded safe XML.", exception);
        }
        XNamespace cp = ContentPackageNamespace;
        XNamespace adl = AdlContentPackageNamespace;
        XNamespace xsi = XmlSchemaInstanceNamespace;
        var root = document.Root;
        var identifier = "MANIFEST-" + runtime.CourseIdentifier;
        var organizationIdentifier = "ORG-" + runtime.CourseIdentifier;
        var itemIdentifier = "ITEM-" + runtime.CourseIdentifier;
        var resourceIdentifier = "RESOURCE-" + runtime.CourseIdentifier;
        if (document.Nodes().Any(node => node is not XElement && (node is not XText text || !string.IsNullOrWhiteSpace(text.Value)))
            || document.DescendantNodes().Any(node => node is XComment or XProcessingInstruction or XDocumentType)
            || document.Declaration?.Encoding?.ToLowerInvariant() != "utf-8" || root?.Name != cp + "manifest"
            || root.Attribute("identifier")?.Value != identifier || root.Attribute("version")?.Value != "1.0"
            || root.Attribute(xsi + "schemaLocation")?.Value != SchemaLocation
            || !root.Elements().Select(item => item.Name).SequenceEqual([cp + "metadata", cp + "organizations", cp + "resources"]))
            throw new InvalidDataException("The resume archive manifest root or element order is invalid.");
        RequireManifestAttributes(root, "identifier", "version", "schemaLocation");

        var metadata = root.Element(cp + "metadata")!;
        if (metadata.HasAttributes
            || !metadata.Elements().Select(item => item.Name).SequenceEqual([cp + "schema", cp + "schemaversion"])
            || metadata.Element(cp + "schema")?.Value != "ADL SCORM"
            || metadata.Element(cp + "schemaversion")?.Value != "1.2")
            throw new InvalidDataException("The resume archive manifest metadata is invalid.");
        var organizations = root.Element(cp + "organizations")!;
        var organization = organizations.Elements(cp + "organization").SingleOrDefault();
        if (organizations.Elements().Count() != 1 || organization == null
            || organizations.Attribute("default")?.Value != organizationIdentifier)
            throw new InvalidDataException("The resume archive organization collection is invalid.");
        RequireManifestAttributes(organizations, "default");
        if (organization.Attribute("identifier")?.Value != organizationIdentifier
            || !organization.Elements().Select(item => item.Name).SequenceEqual([cp + "title", cp + "item"])
            || organization.Element(cp + "title")?.Value != runtime.Title)
            throw new InvalidDataException("The resume archive organization is invalid.");
        RequireManifestAttributes(organization, "identifier");
        var item = organization.Element(cp + "item")!;
        if (item.Attribute("identifier")?.Value != itemIdentifier
            || item.Attribute("identifierref")?.Value != resourceIdentifier
            || item.Attribute("isvisible")?.Value != "true"
            || !item.Elements().Select(child => child.Name).SequenceEqual([cp + "title"])
            || item.Element(cp + "title")?.Value != runtime.Title)
            throw new InvalidDataException("The resume archive item is invalid.");
        RequireManifestAttributes(item, "identifier", "identifierref", "isvisible");

        var resources = root.Element(cp + "resources")!;
        var resource = resources.Elements(cp + "resource").SingleOrDefault();
        if (resources.HasAttributes || resources.Elements().Count() != 1 || resource == null
            || resource.Attribute("identifier")?.Value != resourceIdentifier
            || resource.Attribute("type")?.Value != "webcontent"
            || resource.Attribute(adl + "scormtype")?.Value != "sco"
            || resource.Attribute("href")?.Value != runtime.LaunchHref)
            throw new InvalidDataException("The resume archive resource is invalid.");
        RequireManifestAttributes(resource, "identifier", "type", "scormtype", "href");
        var files = resource.Elements().ToArray();
        if (files.Any(file => file.Name != cp + "file" || file.HasElements)
            || !files.Select(file => file.Attribute("href")?.Value)
                .SequenceEqual(runtime.Files.Select(file => file.RelativePath)))
            throw new InvalidDataException("The resume archive manifest file list is invalid.");
        foreach (var manifestFile in files) RequireManifestAttributes(manifestFile, "href");
    }

    private static void RequireManifestAttributes(XElement element, params string[] expectedLocalNames)
    {
        var names = element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration)
            .Select(attribute => attribute.Name.LocalName).ToArray();
        if (names.Length != expectedLocalNames.Length
            || !new HashSet<string>(names, StringComparer.Ordinal).SetEquals(expectedLocalNames))
            throw new InvalidDataException("A resume archive manifest element has unexpected attributes.");
    }
}
