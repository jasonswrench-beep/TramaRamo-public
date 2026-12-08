using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryInstallerIdentityLedgerEvidence(
    string LedgerPath,
    long LedgerSize,
    string LedgerSha256,
    Guid UpgradeCode,
    int PreviousReleaseCount,
    string? HighestPreviousVersion,
    string ProposedVersion,
    Guid ProposedProductCode,
    Guid ProposedPackageCode,
    bool VersionStrictlyIncreases,
    bool ProductCodeIsFresh,
    bool PackageCodeIsFresh);

public static partial class StoryStandaloneRelease
{
    private sealed record InstallerIdentityLedgerAttestation(StoryInstallerComponentPlan Plan, string LedgerPath);
    private static readonly ConditionalWeakTable<StoryInstallerIdentityLedgerEvidence, InstallerIdentityLedgerAttestation> InstallerIdentityLedgers = new();

    /// <summary>
    /// Reads one explicit external planning ledger and proves the proposed MSI
    /// version and build identities do not reuse an earlier family member.
    /// It does not create or update the ledger or author an installer.
    /// </summary>
    public static StoryInstallerIdentityLedgerEvidence InspectInstallerIdentityLedger(
        StoryInstallerComponentPlan plan,
        string ledgerPath)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(ledgerPath);
        var currentPlan = VerifyCurrentInstallerComponentPlan(plan);
        var path = Path.GetFullPath(ledgerPath);
        var parent = Path.GetDirectoryName(path) ?? throw new InvalidDataException("The installer identity ledger has no parent directory.");
        EnsureRealPath(parent);
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 2 or > 1024 * 1024)
            throw new InvalidDataException("The installer identity ledger is missing, linked or outside the supported size limit.");
        var recordedLength = file.Length;
        var recordedWriteTime = file.LastWriteTimeUtc.Ticks;
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != recordedLength) throw new IOException("The installer identity ledger changed during inspection.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The installer identity ledger must be strict UTF-8 without a byte-order mark.");
        _ = new UTF8Encoding(false, true).GetString(bytes);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length != recordedLength
            || file.LastWriteTimeUtc.Ticks != recordedWriteTime)
            throw new IOException("The installer identity ledger changed during inspection.");

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 8
        });
        var root = document.RootElement;
        RequireExactProperties(root, "installer identity ledger", "schema", "status", "product_name", "upgrade_code", "releases");
        if (GetRequiredString(root, "schema", 80) != "storycanvas-installer-identity-ledger-v1"
            || GetRequiredString(root, "status", 80) != "planning-history-not-installer"
            || GetRequiredString(root, "product_name", 80) != currentPlan.ProductName)
            throw new InvalidDataException("The installer identity ledger schema, status or product is unsupported.");
        var upgradeCode = ReadManifestGuid(root, "upgrade_code");
        if (upgradeCode != InstallerUpgradeCode || upgradeCode != currentPlan.UpgradeCode)
            throw new InvalidDataException("The installer identity ledger does not belong to the permanent TramaRamo installer family.");
        var releases = GetRequiredUniqueProperty(root, "releases");
        if (releases.ValueKind != JsonValueKind.Array || releases.GetArrayLength() > 256)
            throw new InvalidDataException("The installer identity ledger release count is outside the supported boundary.");

        var versions = new HashSet<string>(StringComparer.Ordinal);
        var productCodes = new HashSet<Guid>();
        var packageCodes = new HashSet<Guid>();
        Version? highest = null;
        string? highestText = null;
        foreach (var release in releases.EnumerateArray())
        {
            RequireExactProperties(release, "installer identity release", "version", "product_code", "package_code",
                "payload_inventory_sha256", "component_manifest_sha256");
            var versionText = GetRequiredString(release, "version", 32);
            if (!VersionPattern.IsMatch(versionText) || !versions.Add(versionText))
                throw new InvalidDataException("An installer identity ledger version is invalid or duplicated.");
            var version = Version.Parse(versionText);
            if (highest != null && version <= highest)
                throw new InvalidDataException("Installer identity ledger releases must be in strictly increasing version order.");
            highest = version;
            highestText = versionText;
            var productCode = ReadManifestGuid(release, "product_code");
            var packageCode = ReadManifestGuid(release, "package_code");
            if (productCode == Guid.Empty || packageCode == Guid.Empty || productCode == packageCode
                || productCode == upgradeCode || packageCode == upgradeCode
                || !productCodes.Add(productCode) || !packageCodes.Add(packageCode)
                || productCodes.Contains(packageCode) || packageCodes.Contains(productCode))
                throw new InvalidDataException("The installer identity ledger reuses or crosses a product/package/family identity.");
            _ = ReadManifestHash(release, "payload_inventory_sha256");
            _ = ReadManifestHash(release, "component_manifest_sha256");
        }

        var proposedVersion = Version.Parse(currentPlan.ProductVersion);
        if (highest != null && proposedVersion <= highest)
            throw new InvalidDataException("The proposed installer version is not newer than every recorded family member.");
        if (productCodes.Contains(currentPlan.ProductCode) || packageCodes.Contains(currentPlan.ProductCode))
            throw new InvalidDataException("The proposed ProductCode was already used by the installer family.");
        if (packageCodes.Contains(currentPlan.PackageCode) || productCodes.Contains(currentPlan.PackageCode))
            throw new InvalidDataException("The proposed PackageCode was already used by the installer family.");

        _ = VerifyCurrentInstallerComponentPlan(currentPlan);
        var evidence = new StoryInstallerIdentityLedgerEvidence(path, recordedLength,
            Convert.ToHexString(SHA256.HashData(bytes)), upgradeCode, releases.GetArrayLength(), highestText,
            currentPlan.ProductVersion, currentPlan.ProductCode, currentPlan.PackageCode, true, true, true);
        InstallerIdentityLedgers.Add(evidence, new InstallerIdentityLedgerAttestation(plan, path));
        return evidence;
    }

    public static StoryInstallerIdentityLedgerEvidence VerifyCurrentInstallerIdentityLedger(
        StoryInstallerIdentityLedgerEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!InstallerIdentityLedgers.TryGetValue(evidence, out var attestation))
            throw new InvalidOperationException("The installer identity ledger evidence was not created by this process.");
        var current = InspectInstallerIdentityLedger(attestation.Plan, attestation.LedgerPath);
        if (current != evidence)
            throw new IOException("The installer identity ledger, proposed plan or exact payload changed after inspection.");
        return current;
    }
}
