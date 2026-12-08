using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TramaRamo.Core;

public sealed record StoryInstallerManifestComponentEvidence(
    string ComponentId,
    Guid ComponentGuid,
    string RelativePath,
    long Size,
    string Sha256,
    bool IsApplicationEntryPoint);

public sealed record StoryInstallerComponentManifestEvidence(
    string ManifestPath,
    long Size,
    string Sha256,
    string ProductVersion,
    Guid UpgradeCode,
    Guid ProductCode,
    Guid PackageCode,
    string PayloadInventorySha256,
    string EntryPoint,
    string EntryPointComponentId,
    IReadOnlyList<StoryInstallerManifestComponentEvidence> Components);

public static partial class StoryStandaloneRelease
{
    private static readonly Regex InstallerComponentIdPattern = new("\\Acmp_[0-9a-f]{32}\\z", RegexOptions.CultureInvariant);

    /// <summary>Independently reads the abstract planning manifest without process attestation.</summary>
    public static StoryInstallerComponentManifestEvidence InspectInstallerComponentManifestFile(string manifestPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestPath);
        var path = Path.GetFullPath(manifestPath);
        var parent = Path.GetDirectoryName(path) ?? throw new InvalidDataException("The installer manifest has no parent directory.");
        EnsureRealPath(parent);
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 2 or > 2 * 1024 * 1024)
            throw new InvalidDataException("The installer manifest is missing, linked or outside the supported size limit.");
        var recordedLength = file.Length;
        var recordedWriteTime = file.LastWriteTimeUtc.Ticks;
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != recordedLength) throw new IOException("The installer manifest changed during inspection.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The installer manifest must be strict UTF-8 without a byte-order mark.");
        _ = new UTF8Encoding(false, true).GetString(bytes);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length != recordedLength
            || file.LastWriteTimeUtc.Ticks != recordedWriteTime)
            throw new IOException("The installer manifest changed during inspection.");

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 10
        });
        var root = document.RootElement;
        RequireExactProperties(root, "installer manifest", "schema", "status", "product_name", "product_version",
            "upgrade_code", "product_code", "package_code", "scope", "install_root_token", "install_directory",
            "payload_inventory_sha256", "entry_point", "entry_point_component_id", "policy", "components");
        if (GetRequiredString(root, "schema", 80) != "storycanvas-installer-component-plan-v1"
            || GetRequiredString(root, "status", 80) != "planning-only-not-wix-or-msi"
            || GetRequiredString(root, "product_name", 80) != StoryProductNames.InstallerProductName)
            throw new InvalidDataException("The installer manifest schema, status or product is unsupported.");
        var version = GetRequiredString(root, "product_version", 32);
        if (!VersionPattern.IsMatch(version)) throw new InvalidDataException("The installer manifest product version is not canonical.");
        var upgrade = ReadManifestGuid(root, "upgrade_code");
        var product = ReadManifestGuid(root, "product_code");
        var package = ReadManifestGuid(root, "package_code");
        if (upgrade != InstallerUpgradeCode || product == Guid.Empty || package == Guid.Empty
            || product == package || product == upgrade || package == upgrade)
            throw new InvalidDataException("The installer manifest family/build identities are invalid.");
        if (GetRequiredString(root, "scope", 32) != StoryInstallerScope.PerUser.ToString()
            || GetRequiredString(root, "install_root_token", 64) != "LocalAppDataFolder"
            || GetRequiredString(root, "install_directory", 120) != StoryProductNames.InstallDirectory)
            throw new InvalidDataException("The installer manifest crossed the closed per-user install boundary.");
        var payloadHash = ReadManifestHash(root, "payload_inventory_sha256");
        var entryPoint = GetRequiredString(root, "entry_point", 240);
        ValidateRelativePath(entryPoint);
        var entryComponentId = GetRequiredString(root, "entry_point_component_id", 80);
        if (!InstallerComponentIdPattern.IsMatch(entryComponentId)) throw new InvalidDataException("The entrypoint component ID is invalid.");

        var policy = GetRequiredUniqueProperty(root, "policy");
        RequireExactProperties(policy, "installer manifest policy", "create_start_menu_shortcut", "create_desktop_shortcut",
            "register_story_file_association", "preserve_user_data_on_uninstall");
        if (!ReadRequiredBoolean(policy, "create_start_menu_shortcut")
            || ReadRequiredBoolean(policy, "create_desktop_shortcut")
            || ReadRequiredBoolean(policy, "register_story_file_association")
            || !ReadRequiredBoolean(policy, "preserve_user_data_on_uninstall"))
            throw new InvalidDataException("The installer manifest crossed the conservative shortcut/association/user-data policy.");

        var componentsElement = GetRequiredUniqueProperty(root, "components");
        if (componentsElement.ValueKind != JsonValueKind.Array || componentsElement.GetArrayLength() is < 5 or > 512)
            throw new InvalidDataException("The installer manifest component count is outside the closed payload boundary.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var guids = new HashSet<Guid>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var components = new List<StoryInstallerManifestComponentEvidence>();
        foreach (var item in componentsElement.EnumerateArray())
        {
            RequireExactProperties(item, "installer manifest component", "id", "guid", "relative_path", "size", "sha256", "application_entry_point");
            var id = GetRequiredString(item, "id", 80);
            var guid = ReadManifestGuid(item, "guid");
            var relativePath = GetRequiredString(item, "relative_path", 240);
            ValidateRelativePath(relativePath);
            var sizeElement = GetRequiredUniqueProperty(item, "size");
            if (sizeElement.ValueKind != JsonValueKind.Number || !sizeElement.TryGetInt64(out var size) || size <= 0)
                throw new InvalidDataException("An installer manifest component has an invalid file size.");
            var sha = ReadManifestHash(item, "sha256");
            var isEntry = ReadRequiredBoolean(item, "application_entry_point");
            if (!InstallerComponentIdPattern.IsMatch(id) || guid == Guid.Empty || !ids.Add(id) || !guids.Add(guid) || !paths.Add(relativePath))
                throw new InvalidDataException("The installer manifest has an invalid or colliding component identity/path.");
            components.Add(new StoryInstallerManifestComponentEvidence(id, guid, relativePath, size, sha, isEntry));
        }
        if (!components.Select(item => item.RelativePath).SequenceEqual(components.Select(item => item.RelativePath).OrderBy(value => value, StringComparer.Ordinal), StringComparer.Ordinal)
            || components.Count(item => item.IsApplicationEntryPoint) != 1
            || components.Single(item => item.IsApplicationEntryPoint).RelativePath != entryPoint
            || components.Single(item => item.IsApplicationEntryPoint).ComponentId != entryComponentId)
            throw new InvalidDataException("The installer manifest component order or entrypoint ownership is invalid.");
        return new StoryInstallerComponentManifestEvidence(path, recordedLength, Convert.ToHexString(SHA256.HashData(bytes)),
            version, upgrade, product, package, payloadHash, entryPoint, entryComponentId, components.AsReadOnly());
    }

    private static Guid ReadManifestGuid(JsonElement owner, string propertyName)
    {
        var value = GetRequiredString(owner, propertyName, 36);
        if (!Guid.TryParseExact(value, "D", out var result)) throw new InvalidDataException("An installer manifest GUID is not canonical.");
        return result;
    }

    private static string ReadManifestHash(JsonElement owner, string propertyName)
    {
        var value = GetRequiredString(owner, propertyName, 64);
        if (!UpperSha256Pattern.IsMatch(value)) throw new InvalidDataException("An installer manifest SHA-256 is not canonical uppercase hexadecimal.");
        return value;
    }
}
