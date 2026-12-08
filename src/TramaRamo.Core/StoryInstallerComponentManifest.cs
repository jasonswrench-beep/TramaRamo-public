using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryInstallerComponentManifest(
    string Schema,
    string Status,
    string Utf8Json,
    int Utf8ByteCount,
    string Utf8Sha256);

public static partial class StoryStandaloneRelease
{
    private sealed record InstallerManifestAttestation(StoryInstallerComponentPlan Plan);
    private static readonly ConditionalWeakTable<StoryInstallerComponentManifest, InstallerManifestAttestation> InstallerManifests = new();

    /// <summary>
    /// Renders the exact current component plan as an abstract review manifest.
    /// This is deliberately not WiX source and not an MSI database.
    /// </summary>
    public static StoryInstallerComponentManifest RenderInstallerComponentManifest(StoryInstallerComponentPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var current = VerifyCurrentInstallerComponentPlan(plan);
        using var output = new MemoryStream();
        using (var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", "storycanvas-installer-component-plan-v1");
            writer.WriteString("status", "planning-only-not-wix-or-msi");
            writer.WriteString("product_name", current.ProductName);
            writer.WriteString("product_version", current.ProductVersion);
            writer.WriteString("upgrade_code", current.UpgradeCode.ToString("D"));
            writer.WriteString("product_code", current.ProductCode.ToString("D"));
            writer.WriteString("package_code", current.PackageCode.ToString("D"));
            writer.WriteString("scope", current.Scope.ToString());
            writer.WriteString("install_root_token", current.InstallRootToken);
            writer.WriteString("install_directory", current.InstallDirectory);
            writer.WriteString("payload_inventory_sha256", current.PayloadInventorySha256);
            writer.WriteString("entry_point", current.EntryPoint);
            writer.WriteString("entry_point_component_id", current.EntryPointComponentId);
            writer.WriteStartObject("policy");
            writer.WriteBoolean("create_start_menu_shortcut", current.CreateStartMenuShortcut);
            writer.WriteBoolean("create_desktop_shortcut", current.CreateDesktopShortcut);
            writer.WriteBoolean("register_story_file_association", current.RegisterStoryFileAssociation);
            writer.WriteBoolean("preserve_user_data_on_uninstall", current.PreserveUserDataOnUninstall);
            writer.WriteEndObject();
            writer.WriteStartArray("components");
            foreach (var component in current.Components)
            {
                writer.WriteStartObject();
                writer.WriteString("id", component.ComponentId);
                writer.WriteString("guid", component.ComponentGuid.ToString("D"));
                writer.WriteString("relative_path", component.RelativePath);
                writer.WriteNumber("size", component.Size);
                writer.WriteString("sha256", component.Sha256);
                writer.WriteBoolean("application_entry_point", component.IsApplicationEntryPoint);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        var bytes = output.ToArray();
        var json = new UTF8Encoding(false, true).GetString(bytes);
        var manifest = new StoryInstallerComponentManifest("storycanvas-installer-component-plan-v1",
            "planning-only-not-wix-or-msi", json, bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
        InstallerManifests.Add(manifest, new InstallerManifestAttestation(plan));
        return manifest;
    }

    public static StoryInstallerComponentManifest VerifyCurrentInstallerComponentManifest(StoryInstallerComponentManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (!InstallerManifests.TryGetValue(manifest, out var attestation))
            throw new InvalidOperationException("The installer component manifest was not created by this process.");
        var current = RenderInstallerComponentManifest(attestation.Plan);
        if (current.Schema != manifest.Schema || current.Status != manifest.Status || current.Utf8Json != manifest.Utf8Json
            || current.Utf8ByteCount != manifest.Utf8ByteCount || current.Utf8Sha256 != manifest.Utf8Sha256)
            throw new IOException("The installer component manifest, plan or payload changed after rendering.");
        return current;
    }
}
