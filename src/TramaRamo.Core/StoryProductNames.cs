namespace TramaRamo.Core;

/// <summary>
/// The product's visible and file names. The product is called TramaRamo ("trama" is plot, "ramo" is branch); code
/// namespaces, the Core library, app-data folders, clipboard formats, export script globals, file schema identifiers and the
/// installer UpgradeCode keep their earlier StoryCanvas identities so existing recovery data, settings and files stay valid.
/// </summary>
public static class StoryProductNames
{
    /// <summary>The name shown to people.</summary>
    public const string DisplayName = "TramaRamo";

    /// <summary>The desktop app's assembly name, and so the first-party application component in the release payload.</summary>
    public const string AppAssembly = "TramaRamo";

    /// <summary>The installer's visible product name and per-user install folder. The UpgradeCode family is unchanged.</summary>
    public const string InstallerProductName = DisplayName;
    public const string InstallDirectory = "Programs/" + DisplayName;

    /// <summary>
    /// Where the app keeps its data. This stays the earlier StoryCanvas folder so recovery snapshots and settings survive
    /// the rename; the installer preserves it on uninstall.
    /// </summary>
    public const string UserDataRootToken = "LocalAppDataFolder/StoryCanvas";

    /// <summary>The shared library's assembly name (unchanged).</summary>
    public const string CoreAssembly = "TramaRamo.Core";

    public const string Executable = AppAssembly + ".exe";
    public const string AppLibrary = AppAssembly + ".dll";
    public const string CoreLibrary = CoreAssembly + ".dll";
    public const string DependencyFile = AppAssembly + ".deps.json";
    public const string RuntimeConfigFile = AppAssembly + ".runtimeconfig.json";
}
