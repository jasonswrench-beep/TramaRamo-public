using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryReleaseSbomComponent(
    string BomReference,
    string Name,
    string Version,
    string ComponentType,
    bool DistributedInPayload,
    bool ExternallySupplied,
    string LicenseDisposition,
    IReadOnlyList<string> PublishedPaths);

public sealed record StoryReleaseSbomDependency(string SourceBomReference, IReadOnlyList<string> DependsOn);

public sealed record StoryReleaseSbomEvidence(
    string Format,
    string SpecificationVersion,
    string ProductVersion,
    string PayloadInventorySha256,
    string DependencyFileSha256,
    int ComponentCount,
    int DistributedThirdPartyComponentCount,
    bool DistributedThirdPartyLicenseReviewComplete,
    IReadOnlyList<StoryReleaseSbomComponent> Components,
    IReadOnlyList<StoryReleaseSbomDependency> Dependencies,
    string Utf8Json,
    string Utf8JsonSha256);

public static partial class StoryStandaloneRelease
{
    private sealed record SbomAttestation(StoryStandaloneReleaseInventory Inventory);
    private static readonly ConditionalWeakTable<StoryReleaseSbomEvidence, SbomAttestation> SbomEvidence = new();

    /// <summary>
    /// Produces a deterministic CycloneDX JSON SBOM only for the current closed
    /// first-party payload. A distributed package component is rejected until
    /// separate exact license evidence is designed and supplied.
    /// </summary>
    public static StoryReleaseSbomEvidence CreateClosedSbomEvidence(StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        var security = ReviewFrameworkDependentPayload(inventory);
        if (!security.Passed) throw new InvalidDataException("The payload must pass the closed security review before SBOM creation.");
        var deployment = InspectWindowsDeployment(inventory);
        var dependencyEvidence = InspectFrameworkDependentDependencies(inventory);

        var declared = inventory.Files.Single(file => file.RelativePath == dependencyEvidence.DependencyFilePath);
        var path = Path.Combine(inventory.SourceDirectory, declared.RelativePath);
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != declared.Size) throw new IOException("The dependency document changed before SBOM creation.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(declared.Sha256)))
            throw new IOException("The dependency document hash changed before SBOM creation.");

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 32
        });
        var libraries = GetRequiredUniqueProperty(document.RootElement, "libraries");
        RequireObject(libraries, "libraries");
        EnsureUniqueProperties(libraries, "libraries");

        var components = new List<StoryReleaseSbomComponent>();
        foreach (var library in libraries.EnumerateObject())
        {
            ValidateLibraryKey(library.Name);
            RequireObject(library.Value, "library metadata");
            EnsureUniqueProperties(library.Value, "library metadata");
            var type = GetRequiredString(library.Value, "type", 32);
            var split = library.Name.Split('/');
            if (!type.Equals("project", StringComparison.Ordinal))
                throw new NotSupportedException("A distributed third-party dependency requires separate exact license evidence before SBOM acceptance.");
            if (split[1] != inventory.ProductVersion || split[0] is not (StoryProductNames.AppAssembly or StoryProductNames.CoreAssembly))
                throw new InvalidDataException("The closed first-party SBOM contains an unexpected project component.");
            var paths = dependencyEvidence.RuntimeAssets
                .Where(asset => asset.Library == library.Name)
                .Select(asset => asset.PublishedPath)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();
            if (paths.Length != 1) throw new InvalidDataException("Each first-party component must own exactly one published managed assembly.");
            components.Add(new StoryReleaseSbomComponent(
                "component:" + library.Name,
                split[0],
                split[1],
                split[0] == StoryProductNames.AppAssembly ? "application" : "library",
                true,
                false,
                "First-party TramaRamo component; product licensing applies.",
                Array.AsReadOnly(paths)));
        }
        if (components.Count != 2) throw new InvalidDataException("The closed first-party SBOM requires exactly the TramaRamo application and Core library.");

        foreach (var framework in deployment.Frameworks)
        {
            components.Add(new StoryReleaseSbomComponent(
                "framework:" + framework.Name + "/" + framework.Version,
                framework.Name,
                framework.Version,
                "framework",
                false,
                true,
                "Externally supplied .NET shared-framework prerequisite; not distributed in this payload.",
                Array.Empty<string>()));
        }
        components.Sort((left, right) => StringComparer.Ordinal.Compare(left.BomReference, right.BomReference));

        var dependencyMap = components.ToDictionary(component => component.BomReference,
            _ => new SortedSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var edge in dependencyEvidence.Dependencies)
            dependencyMap["component:" + edge.SourceLibrary].Add("component:" + edge.TargetLibrary);
        var applicationReference = "component:" + StoryProductNames.AppAssembly + "/" + inventory.ProductVersion;
        foreach (var framework in deployment.Frameworks)
            dependencyMap[applicationReference].Add("framework:" + framework.Name + "/" + framework.Version);
        var dependencies = dependencyMap
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new StoryReleaseSbomDependency(pair.Key, Array.AsReadOnly(pair.Value.ToArray())))
            .ToList();

        var jsonBytes = RenderSbomJson(inventory, components, dependencies);
        var json = new UTF8Encoding(false, true).GetString(jsonBytes);
        var evidence = new StoryReleaseSbomEvidence(
            "CycloneDX",
            "1.6",
            inventory.ProductVersion,
            inventory.InventorySha256,
            dependencyEvidence.DependencyFileSha256,
            components.Count,
            0,
            true,
            components.AsReadOnly(),
            dependencies.AsReadOnly(),
            json,
            Convert.ToHexString(SHA256.HashData(jsonBytes)));
        VerifyCurrentInventory(inventory);
        SbomEvidence.Add(evidence, new SbomAttestation(inventory));
        return evidence;
    }

    public static StoryReleaseSbomEvidence VerifyCurrentClosedSbomEvidence(StoryReleaseSbomEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!SbomEvidence.TryGetValue(evidence, out var attestation))
            throw new InvalidOperationException("The SBOM evidence was not created by this process.");
        var current = CreateClosedSbomEvidence(attestation.Inventory);
        if (current.Format != evidence.Format || current.SpecificationVersion != evidence.SpecificationVersion
            || current.ProductVersion != evidence.ProductVersion || current.PayloadInventorySha256 != evidence.PayloadInventorySha256
            || current.DependencyFileSha256 != evidence.DependencyFileSha256 || current.ComponentCount != evidence.ComponentCount
            || current.DistributedThirdPartyComponentCount != evidence.DistributedThirdPartyComponentCount
            || current.DistributedThirdPartyLicenseReviewComplete != evidence.DistributedThirdPartyLicenseReviewComplete
            || current.Utf8Json != evidence.Utf8Json || current.Utf8JsonSha256 != evidence.Utf8JsonSha256)
            throw new IOException("The SBOM evidence or payload changed after creation.");
        return current;
    }

    private static byte[] RenderSbomJson(StoryStandaloneReleaseInventory inventory,
        IReadOnlyList<StoryReleaseSbomComponent> components, IReadOnlyList<StoryReleaseSbomDependency> dependencies)
    {
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("bomFormat", "CycloneDX");
            writer.WriteString("specVersion", "1.6");
            writer.WriteNumber("version", 1);
            writer.WriteStartObject("metadata");
            writer.WriteStartObject("component");
            writer.WriteString("type", "application");
            writer.WriteString("bom-ref", "component:" + StoryProductNames.AppAssembly + "/" + inventory.ProductVersion);
            writer.WriteString("name", StoryProductNames.DisplayName);
            writer.WriteString("version", inventory.ProductVersion);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteStartArray("components");
            foreach (var component in components)
            {
                writer.WriteStartObject();
                writer.WriteString("type", component.ComponentType);
                writer.WriteString("bom-ref", component.BomReference);
                writer.WriteString("name", component.Name);
                writer.WriteString("version", component.Version);
                writer.WriteString("scope", component.ExternallySupplied ? "excluded" : "required");
                writer.WriteStartArray("properties");
                WriteSbomProperty(writer, "storycanvas:distributed-in-payload", component.DistributedInPayload ? "true" : "false");
                WriteSbomProperty(writer, "storycanvas:license-disposition", component.LicenseDisposition);
                foreach (var publishedPath in component.PublishedPaths)
                    WriteSbomProperty(writer, "storycanvas:published-path", publishedPath);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("dependencies");
            foreach (var dependency in dependencies)
            {
                writer.WriteStartObject();
                writer.WriteString("ref", dependency.SourceBomReference);
                writer.WriteStartArray("dependsOn");
                foreach (var target in dependency.DependsOn) writer.WriteStringValue(target);
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return output.ToArray();
    }

    private static void WriteSbomProperty(Utf8JsonWriter writer, string name, string value)
    {
        writer.WriteStartObject();
        writer.WriteString("name", name);
        writer.WriteString("value", value);
        writer.WriteEndObject();
    }
}
