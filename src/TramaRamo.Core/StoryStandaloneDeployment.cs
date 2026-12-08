using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TramaRamo.Core;

public enum StoryWindowsDeploymentKind
{
    FrameworkDependent,
    SelfContained
}

public sealed record StoryWindowsRuntimeFramework(string Name, string Version);

public sealed record StoryWindowsDeploymentEvidence(
    StoryWindowsDeploymentKind Kind,
    string TargetFramework,
    string RuntimeConfigPath,
    long RuntimeConfigSize,
    string RuntimeConfigSha256,
    bool RequiresWindowsDesktopRuntime,
    IReadOnlyList<StoryWindowsRuntimeFramework> Frameworks);

public static partial class StoryStandaloneRelease
{
    private static readonly Regex TargetFrameworkPattern = new("\\Anet10\\.0(?:-windows(?:[0-9]+\\.[0-9]+)?)?\\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex RuntimeVersionPattern = new("\\A10\\.0\\.(?:0|[1-9][0-9]{0,5})(?:-[0-9A-Za-z.-]{1,40})?\\z", RegexOptions.CultureInvariant);

    /// <summary>
    /// Reads only the exact inventoried runtimeconfig and classifies the
    /// .NET Windows Desktop deployment boundary. It installs no prerequisite.
    /// </summary>
    public static StoryWindowsDeploymentEvidence InspectWindowsDeployment(StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        var declared = inventory.Files.SingleOrDefault(file => file.RelativePath.Equals(StoryProductNames.RuntimeConfigFile, StringComparison.Ordinal))
            ?? throw new InvalidDataException($"The release inventory has no exact {StoryProductNames.RuntimeConfigFile}.");
        if (declared.Size is < 2 or > 64 * 1024)
            throw new InvalidDataException("The runtime configuration exceeds the supported size limit.");
        var path = Path.Combine(inventory.SourceDirectory, declared.RelativePath);
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != declared.Size) throw new IOException("The runtime configuration changed after inventory.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(declared.Sha256)))
            throw new IOException("The runtime configuration hash changed after inventory.");
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The runtime configuration must be strict UTF-8 without a byte-order mark.");
        _ = new UTF8Encoding(false, true).GetString(bytes);

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 16
        });
        var root = document.RootElement;
        RequireObject(root, "runtime configuration");
        EnsureUniqueProperties(root, "runtime configuration");
        var options = GetRequiredUniqueProperty(root, "runtimeOptions");
        RequireObject(options, "runtimeOptions");
        EnsureUniqueProperties(options, "runtimeOptions");
        var tfm = GetRequiredString(options, "tfm", 32);
        if (!TargetFrameworkPattern.IsMatch(tfm))
            throw new NotSupportedException("The runtime configuration does not target the supported .NET 10 Windows boundary.");

        var hasFramework = TryGetUniqueProperty(options, "framework", out var single);
        var hasFrameworks = TryGetUniqueProperty(options, "frameworks", out var plural);
        var hasIncluded = TryGetUniqueProperty(options, "includedFrameworks", out var included);
        if ((hasFramework ? 1 : 0) + (hasFrameworks ? 1 : 0) + (hasIncluded ? 1 : 0) != 1)
            throw new InvalidDataException("The runtime configuration must declare exactly one framework family.");

        var kind = hasIncluded ? StoryWindowsDeploymentKind.SelfContained : StoryWindowsDeploymentKind.FrameworkDependent;
        var source = hasIncluded ? included : hasFrameworks ? plural : single;
        var frameworks = new List<StoryWindowsRuntimeFramework>();
        if (hasFramework)
            frameworks.Add(ReadFramework(source));
        else
        {
            if (source.ValueKind != JsonValueKind.Array || source.GetArrayLength() is < 1 or > 8)
                throw new InvalidDataException("The runtime framework list is invalid or too large.");
            foreach (var item in source.EnumerateArray()) frameworks.Add(ReadFramework(item));
        }
        if (frameworks.GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() != 1))
            throw new InvalidDataException("The runtime framework list contains duplicate names.");
        if (!frameworks.Any(item => item.Name == "Microsoft.WindowsDesktop.App")
            || !frameworks.Any(item => item.Name == "Microsoft.NETCore.App"))
            throw new NotSupportedException("TramaRamo requires both Windows Desktop and .NET Core runtime declarations.");
        frameworks.Sort((left, right) => StringComparer.Ordinal.Compare(left.Name, right.Name));

        VerifyCurrentInventory(inventory);
        return new StoryWindowsDeploymentEvidence(kind, tfm, declared.RelativePath, declared.Size, declared.Sha256,
            kind == StoryWindowsDeploymentKind.FrameworkDependent, frameworks.AsReadOnly());
    }

    private static StoryWindowsRuntimeFramework ReadFramework(JsonElement item)
    {
        RequireObject(item, "runtime framework");
        EnsureUniqueProperties(item, "runtime framework");
        var name = GetRequiredString(item, "name", 80);
        var version = GetRequiredString(item, "version", 64);
        if (name is not ("Microsoft.NETCore.App" or "Microsoft.WindowsDesktop.App") || !RuntimeVersionPattern.IsMatch(version))
            throw new NotSupportedException("The runtime framework name or version is outside the closed TramaRamo deployment boundary.");
        return new StoryWindowsRuntimeFramework(name, version);
    }

    private static void RequireObject(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("The " + label + " must be a JSON object.");
    }

    private static void EnsureUniqueProperties(JsonElement element, string label)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!names.Add(property.Name)) throw new InvalidDataException("The " + label + " contains a duplicate property.");
    }

    private static JsonElement GetRequiredUniqueProperty(JsonElement element, string name)
    {
        if (!TryGetUniqueProperty(element, name, out var value))
            throw new InvalidDataException("The runtime configuration is missing " + name + ".");
        return value;
    }

    private static bool TryGetUniqueProperty(JsonElement element, string name, out JsonElement value)
    {
        var found = false;
        value = default;
        foreach (var property in element.EnumerateObject())
            if (property.NameEquals(name))
            {
                if (found) throw new InvalidDataException("The runtime configuration contains duplicate " + name + ".");
                value = property.Value;
                found = true;
            }
        return found;
    }

    private static string GetRequiredString(JsonElement element, string name, int maximumLength)
    {
        var value = GetRequiredUniqueProperty(element, name);
        if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException("The runtime configuration " + name + " must be a string.");
        var text = value.GetString()!;
        if (text.Length is < 1 || text.Length > maximumLength || text != text.Trim() || text.Any(char.IsControl))
            throw new InvalidDataException("The runtime configuration " + name + " is invalid.");
        return text;
    }
}
