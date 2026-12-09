namespace TramaRamo.Core;

/// <summary>
/// The one rule Core uses when it walks up a path's folders refusing symbolic links and reparse points.
/// macOS ships /var, /tmp and /etc as links into /private. Only an administrator can change them, and every
/// macOS user's temporary folder sits below /var, so on macOS those three links, pointing where Apple ships
/// them, are trusted. Every other link, and every link on Windows and Linux, still stops the walk.
/// Checks on a file or folder's own contents stay strict and do not use this rule.
/// </summary>
internal static class StoryPathLinks
{
    private static readonly string[] MacSystemLinks = ["/var", "/tmp", "/etc"];

    /// <summary>True when the folder is a link or reparse point that an upward path walk must refuse.</summary>
    internal static bool IsUntrustedLink(FileSystemInfo item)
    {
        if ((item.Attributes & FileAttributes.ReparsePoint) == 0) return false;
        return !IsMacSystemLink(item);
    }

    private static bool IsMacSystemLink(FileSystemInfo item)
    {
        if (!OperatingSystem.IsMacOS()) return false;
        var path = Path.TrimEndingDirectorySeparator(item.FullName);
        if (Array.IndexOf(MacSystemLinks, path) < 0) return false;
        var target = item.LinkTarget;
        if (target == null) return false;
        target = Path.TrimEndingDirectorySeparator(target);
        // Apple ships these as relative links, such as /var -> private/var.
        return target == "private" + path || target == "/private" + path;
    }
}
