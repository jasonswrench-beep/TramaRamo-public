using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryReleaseRidNativeAbsenceEvidence(
    string ProductVersion,
    string PayloadInventorySha256,
    string DependencyFileSha256,
    string RuntimeTarget,
    string? RuntimeIdentifier,
    StoryWindowsArchitecture EntrypointArchitecture,
    int DistributedManagedAssemblyCount,
    int DeclaredRuntimeTargetAssetCount,
    int PublishedRuntimeTreeFileCount,
    bool NativeAssetsAbsent);

public static partial class StoryStandaloneRelease
{
    private sealed record RidNativeAbsenceAttestation(StoryStandaloneReleaseInventory Inventory);
    private static readonly ConditionalWeakTable<StoryReleaseRidNativeAbsenceEvidence, RidNativeAbsenceAttestation> RidNativeAbsenceEvidence = new();

    /// <summary>
    /// Proves the current closed framework-dependent payload has no declared or
    /// published RID-native assets. Any nonzero native surface rejects until a
    /// separate binary architecture/provenance contract is implemented.
    /// </summary>
    public static StoryReleaseRidNativeAbsenceEvidence ProveFrameworkDependentNativeAbsence(
        StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        var dependencies = InspectFrameworkDependentDependencies(inventory);
        var sbom = CreateClosedSbomEvidence(inventory);
        var architecture = InspectWindowsEntrypointArchitecture(inventory);
        if (sbom.DistributedThirdPartyComponentCount != 0 || !sbom.DistributedThirdPartyLicenseReviewComplete)
            throw new InvalidDataException("Native-absence evidence requires the exact closed first-party SBOM.");
        if (dependencies.RuntimeAssets.Count != 2
            || dependencies.RuntimeAssets.Any(asset => asset.PublishedPath.StartsWith("runtimes/", StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException("The current native-absence proof admits only the two root managed TramaRamo assemblies.");

        var runtimeTreeCount = inventory.Files.Count(file => file.RelativePath.StartsWith("runtimes/", StringComparison.OrdinalIgnoreCase));
        if (runtimeTreeCount != 0)
            throw new NotSupportedException("A published runtimes tree requires separate exact native binary architecture and provenance evidence.");

        var declared = inventory.Files.Single(file => file.RelativePath == dependencies.DependencyFilePath);
        var path = Path.Combine(inventory.SourceDirectory, declared.RelativePath);
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != declared.Size) throw new IOException("The dependency document changed before native-absence inspection.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(declared.Sha256)))
            throw new IOException("The dependency document hash changed before native-absence inspection.");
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
        var targets = GetRequiredUniqueProperty(root, "targets");
        RequireObject(targets, "targets");
        EnsureUniqueProperties(targets, "targets");
        var target = GetRequiredUniqueProperty(targets, dependencies.RuntimeTarget);
        RequireObject(target, "runtime target");
        EnsureUniqueProperties(target, "runtime target");
        var runtimeTargetAssetCount = 0;
        foreach (var library in target.EnumerateObject())
        {
            RequireObject(library.Value, "runtime target library");
            EnsureUniqueProperties(library.Value, "runtime target library");
            if (!TryGetUniqueProperty(library.Value, "runtimeTargets", out var runtimeTargets)) continue;
            RequireObject(runtimeTargets, "runtimeTargets");
            EnsureUniqueProperties(runtimeTargets, "runtimeTargets");
            runtimeTargetAssetCount += runtimeTargets.EnumerateObject().Count();
        }
        if (runtimeTargetAssetCount != 0)
            throw new NotSupportedException("Declared runtime-target assets require separate exact native/managed classification, architecture and provenance evidence.");

        string? runtimeIdentifier = null;
        var slash = dependencies.RuntimeTarget.IndexOf('/');
        if (slash >= 0)
        {
            if (slash == 0 || slash == dependencies.RuntimeTarget.Length - 1
                || dependencies.RuntimeTarget.IndexOf('/', slash + 1) >= 0)
                throw new InvalidDataException("The dependency runtime target contains an unsupported RID form.");
            runtimeIdentifier = dependencies.RuntimeTarget[(slash + 1)..];
            var expected = architecture.Architecture == StoryWindowsArchitecture.X64 ? "win-x64" : "win-arm64";
            if (!runtimeIdentifier.Equals(expected, StringComparison.Ordinal))
                throw new InvalidDataException("The dependency runtime identifier does not match the exact entrypoint architecture.");
        }

        VerifyCurrentInventory(inventory);
        var evidence = new StoryReleaseRidNativeAbsenceEvidence(
            inventory.ProductVersion,
            inventory.InventorySha256,
            dependencies.DependencyFileSha256,
            dependencies.RuntimeTarget,
            runtimeIdentifier,
            architecture.Architecture,
            2,
            runtimeTargetAssetCount,
            runtimeTreeCount,
            true);
        RidNativeAbsenceEvidence.Add(evidence, new RidNativeAbsenceAttestation(inventory));
        return evidence;
    }

    public static StoryReleaseRidNativeAbsenceEvidence VerifyCurrentFrameworkDependentNativeAbsence(
        StoryReleaseRidNativeAbsenceEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!RidNativeAbsenceEvidence.TryGetValue(evidence, out var attestation))
            throw new InvalidOperationException("The native-absence evidence was not created by this process.");
        var current = ProveFrameworkDependentNativeAbsence(attestation.Inventory);
        if (current != evidence)
            throw new IOException("The native-absence evidence or exact payload changed after inspection.");
        return current;
    }
}
