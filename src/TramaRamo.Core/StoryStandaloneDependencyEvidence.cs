using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryReleaseRuntimeAsset(string Library, string DeclaredPath, string PublishedPath);
public sealed record StoryReleaseDependencyEdge(string SourceLibrary, string TargetLibrary);

public sealed record StoryReleaseDependencyEvidence(
    string RuntimeTarget,
    string DependencyFilePath,
    long DependencyFileSize,
    string DependencyFileSha256,
    int LibraryCount,
    IReadOnlyList<StoryReleaseRuntimeAsset> RuntimeAssets,
    IReadOnlyList<StoryReleaseDependencyEdge> Dependencies);

public static partial class StoryStandaloneRelease
{
    /// <summary>
    /// Reads the exact inventoried deps JSON without loading an assembly and
    /// closes its managed runtime assets against the published payload.
    /// </summary>
    public static StoryReleaseDependencyEvidence InspectFrameworkDependentDependencies(StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        var review = ReviewFrameworkDependentPayload(inventory);
        if (!review.Passed) throw new InvalidDataException("The release payload must pass the closed security review before dependency inspection.");
        var declared = inventory.Files.Single(file => file.RelativePath == StoryProductNames.DependencyFile);
        if (declared.Size is < 2 or > 4 * 1024 * 1024)
            throw new InvalidDataException("The dependency document exceeds the supported size limit.");
        var path = Path.Combine(inventory.SourceDirectory, declared.RelativePath);
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != declared.Size) throw new IOException("The dependency document changed after inventory.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(declared.Sha256)))
            throw new IOException("The dependency document hash changed after inventory.");
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The dependency document must be strict UTF-8 without a byte-order mark.");
        _ = new UTF8Encoding(false, true).GetString(bytes);

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 32
        });
        var root = document.RootElement;
        RequireObject(root, "dependency document");
        EnsureUniqueProperties(root, "dependency document");
        var runtimeTargetObject = GetRequiredUniqueProperty(root, "runtimeTarget");
        RequireObject(runtimeTargetObject, "runtimeTarget");
        EnsureUniqueProperties(runtimeTargetObject, "runtimeTarget");
        var runtimeTarget = GetRequiredString(runtimeTargetObject, "name", 160);
        var targets = GetRequiredUniqueProperty(root, "targets");
        var libraries = GetRequiredUniqueProperty(root, "libraries");
        RequireObject(targets, "targets"); RequireObject(libraries, "libraries");
        EnsureUniqueProperties(targets, "targets"); EnsureUniqueProperties(libraries, "libraries");
        var libraryKeys = libraries.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        if (libraryKeys.Count is < 2 or > 1024) throw new InvalidDataException("The dependency library count is outside the supported limit.");
        foreach (var property in libraries.EnumerateObject())
        {
            ValidateLibraryKey(property.Name);
            RequireObject(property.Value, "library metadata");
            EnsureUniqueProperties(property.Value, "library metadata");
        }

        var target = GetRequiredUniqueProperty(targets, runtimeTarget);
        RequireObject(target, "runtime target");
        EnsureUniqueProperties(target, "runtime target");
        if (target.GetRawText().Length > 4 * 1024 * 1024) throw new InvalidDataException("The runtime target is too large.");
        var assets = new List<StoryReleaseRuntimeAsset>();
        var edges = new List<StoryReleaseDependencyEdge>();
        var declaredAssetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in target.EnumerateObject())
        {
            ValidateLibraryKey(library.Name);
            if (!libraryKeys.Contains(library.Name)) throw new InvalidDataException("A runtime target library is missing from the library catalog.");
            RequireObject(library.Value, "runtime target library");
            EnsureUniqueProperties(library.Value, "runtime target library");
            if (TryGetUniqueProperty(library.Value, "dependencies", out var dependencies))
            {
                RequireObject(dependencies, "dependencies"); EnsureUniqueProperties(dependencies, "dependencies");
                foreach (var dependency in dependencies.EnumerateObject())
                {
                    if (dependency.Value.ValueKind != JsonValueKind.String) throw new InvalidDataException("A dependency version is not a string.");
                    var version = dependency.Value.GetString()!;
                    var key = dependency.Name + "/" + version;
                    ValidateLibraryKey(key);
                    if (!libraryKeys.Contains(key)) throw new InvalidDataException("A dependency edge does not resolve to the library catalog.");
                    edges.Add(new StoryReleaseDependencyEdge(library.Name, key));
                }
            }
            ReadAssetObject(library.Name, library.Value, "runtime", assets, declaredAssetPaths);
            ReadAssetObject(library.Name, library.Value, "runtimeTargets", assets, declaredAssetPaths);
        }
        if (assets.Count is < 2 or > 4096) throw new InvalidDataException("The managed runtime asset count is outside the supported limit.");

        var publishedDlls = inventory.Files.Where(file => Path.GetExtension(file.RelativePath).Equals(".dll", StringComparison.OrdinalIgnoreCase)).ToArray();
        var byName = publishedDlls.GroupBy(file => Path.GetFileName(file.RelativePath), StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        if (byName.Any(pair => pair.Value.Length != 1)) throw new InvalidDataException("Published DLL basenames are ambiguous.");
        var closedAssets = new List<StoryReleaseRuntimeAsset>(assets.Count);
        foreach (var asset in assets)
        {
            var name = Path.GetFileName(asset.DeclaredPath);
            if (!name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !byName.TryGetValue(name, out var matches))
                throw new InvalidDataException("A declared managed runtime asset is absent from the published payload.");
            closedAssets.Add(asset with { PublishedPath = matches[0].RelativePath });
        }
        var declaredNames = closedAssets.Select(asset => Path.GetFileName(asset.DeclaredPath)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (publishedDlls.Any(file => !declaredNames.Contains(Path.GetFileName(file.RelativePath))))
            throw new InvalidDataException("A published DLL is absent from the dependency document.");
        if (!declaredNames.Contains(StoryProductNames.AppLibrary) || !declaredNames.Contains(StoryProductNames.CoreLibrary))
            throw new InvalidDataException("The dependency document does not close both TramaRamo managed assemblies.");

        closedAssets.Sort((left, right) => StringComparer.Ordinal.Compare(left.DeclaredPath, right.DeclaredPath));
        edges.Sort((left, right) =>
        {
            var source = StringComparer.Ordinal.Compare(left.SourceLibrary, right.SourceLibrary);
            return source != 0 ? source : StringComparer.Ordinal.Compare(left.TargetLibrary, right.TargetLibrary);
        });
        VerifyCurrentInventory(inventory);
        return new StoryReleaseDependencyEvidence(runtimeTarget, declared.RelativePath, declared.Size, declared.Sha256,
            libraryKeys.Count, closedAssets.AsReadOnly(), edges.AsReadOnly());
    }

    private static void ReadAssetObject(string library, JsonElement owner, string propertyName,
        List<StoryReleaseRuntimeAsset> assets, HashSet<string> declaredPaths)
    {
        if (!TryGetUniqueProperty(owner, propertyName, out var value)) return;
        RequireObject(value, propertyName); EnsureUniqueProperties(value, propertyName);
        foreach (var property in value.EnumerateObject())
        {
            ValidateAssetPath(property.Name);
            RequireObject(property.Value, propertyName + " asset"); EnsureUniqueProperties(property.Value, propertyName + " asset");
            if (!declaredPaths.Add(property.Name)) throw new InvalidDataException("The dependency document contains a case-colliding runtime asset.");
            assets.Add(new StoryReleaseRuntimeAsset(library, property.Name, ""));
        }
    }

    private static void ValidateLibraryKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 240 || value.Any(char.IsControl)
            || value.StartsWith('/') || value.EndsWith('/') || value.Count(character => character == '/') != 1)
            throw new InvalidDataException("The dependency document contains an unsafe library identity.");
        var split = value.Split('/');
        if (split.Any(part => part.Length is < 1 or > 120 || part is "." or ".."))
            throw new InvalidDataException("The dependency document contains an unsafe library identity.");
    }

    private static void ValidateAssetPath(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 240 || value.StartsWith('/') || value.Contains('\\')
            || value.Contains(':') || value.Any(char.IsControl)) throw new InvalidDataException("The dependency document contains an unsafe asset path.");
        var segments = value.Split('/');
        if (segments.Length > 8 || segments.Any(segment => segment.Length is < 1 or > 120 || segment is "." or ".."))
            throw new InvalidDataException("The dependency document contains an unsafe asset path.");
    }
}
