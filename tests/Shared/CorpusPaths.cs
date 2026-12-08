// Shared by every test project through tests/Directory.Build.props (security review T-L4).
// Tracked files name private course folders only by a {label} prefix, such as {cmm125-2017}\M5\Sample Quiz Module 5.story.
// The real folders live in the git-ignored docs/local/corpus-paths.json (or the file named by TRAMARAMO_CORPUS_PATHS).
// Resolve turns a labelled path into a real one; Redact turns real paths in result text back into labels.
#nullable enable

internal static class CorpusPaths
{
    public const string EnvironmentVariable = "TRAMARAMO_CORPUS_PATHS";
    public const string RelativeFile = "docs/local/corpus-paths.json";
    private static readonly object Gate = new();
    private static System.Collections.Generic.IReadOnlyDictionary<string, string>? _labels;
    private static string? _source;

    /// <summary>Returns the path with a leading {label} replaced by its folder. Paths without a label pass through unchanged.</summary>
    public static string Resolve(string path)
    {
        if (string.IsNullOrEmpty(path) || path[0] != '{') return path;
        var close = path.IndexOf('}');
        if (close < 2) return path;
        var label = path.Substring(1, close - 1);
        var rest = path.Substring(close + 1).TrimStart('\\', '/');
        string root;
        if (label == "temp") root = System.IO.Path.GetTempPath();
        else if (label == "user-profile") root = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        else
        {
            var labels = Labels();
            if (!labels.TryGetValue(label, out root!))
                throw new System.InvalidOperationException("Corpus label {" + label + "} is not defined in " + (_source ?? RelativeFile) + ". Add it there; tracked files never hold the real folder.");
        }
        return rest.Length == 0 ? root : System.IO.Path.Combine(root, rest.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }

    /// <summary>Replaces every known real folder (raw, JSON-escaped or forward-slash form) in text with its {label}.</summary>
    public static string Redact(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var pairs = new System.Collections.Generic.List<(string Root, string Label)>();
        System.Collections.Generic.IReadOnlyDictionary<string, string> labels;
        try { labels = Labels(); } catch (System.InvalidOperationException) { labels = new System.Collections.Generic.Dictionary<string, string>(); }
        foreach (var pair in labels) pairs.Add((pair.Value, pair.Key));
        pairs.Add((System.IO.Path.GetTempPath(), "temp"));
        pairs.Add((System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "user-profile"));
        pairs.Sort((a, b) => b.Root.Length.CompareTo(a.Root.Length));
        foreach (var (rawRoot, label) in pairs)
        {
            var root = rawRoot.TrimEnd('\\', '/');
            if (root.Length < 4) continue;
            foreach (var form in new[] { root, root.Replace("\\", "\\\\"), root.Replace('\\', '/') })
                text = text.Replace(form, "{" + label + "}", System.StringComparison.OrdinalIgnoreCase);
        }
        return text;
    }

    /// <summary>File.WriteAllText for result files: the contents are redacted first.</summary>
    public static void WriteAllText(string path, string contents) => System.IO.File.WriteAllText(path, Redact(contents));

    /// <summary>File.WriteAllText for result files: the contents are redacted first.</summary>
    public static void WriteAllText(string path, string contents, System.Text.Encoding encoding) => System.IO.File.WriteAllText(path, Redact(contents), encoding);

    private static System.Collections.Generic.IReadOnlyDictionary<string, string> Labels()
    {
        lock (Gate)
        {
            if (_labels is not null) return _labels;
            var file = Locate() ?? throw new System.InvalidOperationException(
                "Corpus paths file not found. Corpus checks read private courses through " + RelativeFile + " (git-ignored) or the file named by " + EnvironmentVariable + ".");
            using var document = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file));
            var map = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
            foreach (var property in document.RootElement.GetProperty("labels").EnumerateObject())
                map[property.Name] = property.Value.GetString() ?? "";
            _source = file;
            return _labels = map;
        }
    }

    private static string? Locate()
    {
        var configured = System.Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(configured)) return System.IO.File.Exists(configured) ? configured : null;
        foreach (var start in new[] { System.IO.Directory.GetCurrentDirectory(), System.AppContext.BaseDirectory })
        {
            for (var directory = new System.IO.DirectoryInfo(start); directory is not null; directory = directory.Parent)
            {
                var candidate = System.IO.Path.Combine(directory.FullName, "docs", "local", "corpus-paths.json");
                if (System.IO.File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }
}
