using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TramaRamo.Core;

public sealed record StoryInstalledRuntimeRecord(
    string FrameworkName,
    string Version,
    StoryWindowsArchitecture Architecture);

public sealed record StoryInstalledRuntimeEvidence(
    string ReportPath,
    long ReportSize,
    string ReportSha256,
    DateTimeOffset ObservedUtc,
    DateTimeOffset EvaluatedUtc,
    string CollectorName,
    string CollectorSha256,
    StoryWindowsArchitecture Architecture,
    bool ExactRequirementsSatisfied,
    IReadOnlyList<StoryInstalledRuntimeRecord> Runtimes,
    IReadOnlyList<StoryWindowsRuntimeFramework> MissingExactRequirements);

public static partial class StoryStandaloneRelease
{
    private sealed record InstalledRuntimeAttestation(
        StoryRuntimePrerequisitePlan Plan,
        string ReportPath,
        DateTimeOffset EvaluatedUtc);

    private static readonly ConditionalWeakTable<StoryInstalledRuntimeEvidence, InstalledRuntimeAttestation> InstalledRuntimeEvidence = new();

    /// <summary>
    /// Reads one explicit external installed-runtime inventory report. Core does
    /// not probe the registry, run dotnet or apply roll-forward semantics.
    /// </summary>
    public static StoryInstalledRuntimeEvidence InspectInstalledRuntimeEvidence(
        StoryRuntimePrerequisitePlan plan,
        string reportPath,
        DateTimeOffset evaluatedUtc)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(reportPath);
        _ = VerifyCurrentRuntimePrerequisitePlan(plan);
        if (evaluatedUtc.Offset != TimeSpan.Zero || evaluatedUtc.Year is < 2020 or > 2200)
            throw new ArgumentOutOfRangeException(nameof(evaluatedUtc), "Use a bounded UTC evaluation time.");
        var path = Path.GetFullPath(reportPath);
        var parent = Path.GetDirectoryName(path) ?? throw new InvalidDataException("The installed-runtime report has no parent directory.");
        EnsureRealPath(parent);
        var file = new FileInfo(path);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length is < 2 or > 1024 * 1024)
            throw new InvalidDataException("The installed-runtime report is missing, linked or outside the supported size limit.");
        var recordedLength = file.Length;
        var recordedWriteTime = file.LastWriteTimeUtc.Ticks;
        byte[] bytes;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != recordedLength) throw new IOException("The installed-runtime report changed during inspection.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
        }
        if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            throw new InvalidDataException("The installed-runtime report must be strict UTF-8 without a byte-order mark.");
        _ = new UTF8Encoding(false, true).GetString(bytes);
        file.Refresh();
        if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length != recordedLength
            || file.LastWriteTimeUtc.Ticks != recordedWriteTime)
            throw new IOException("The installed-runtime report changed during inspection.");

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false,
            CommentHandling = JsonCommentHandling.Disallow,
            MaxDepth = 8
        });
        var root = document.RootElement;
        RequireExactProperties(root, "installed-runtime report", "schema", "observed_utc", "collector", "collector_sha256", "architecture", "runtimes");
        if (GetRequiredString(root, "schema", 80) != "storycanvas-installed-runtime-evidence-v1")
            throw new InvalidDataException("The installed-runtime report schema is unsupported.");
        var observed = ReadCanonicalUtc(root, "observed_utc");
        if (observed > evaluatedUtc.AddMinutes(5) || evaluatedUtc - observed > TimeSpan.FromDays(7))
            throw new InvalidDataException("The installed-runtime observation is future-dated or older than seven days.");
        var collector = ReadBoundedDisplayString(root, "collector", 120);
        var collectorSha = GetRequiredString(root, "collector_sha256", 64);
        if (!UpperSha256Pattern.IsMatch(collectorSha)) throw new InvalidDataException("The installed-runtime collector SHA-256 is not canonical.");
        var architectureText = GetRequiredString(root, "architecture", 16);
        if (!Enum.TryParse<StoryWindowsArchitecture>(architectureText, ignoreCase: false, out var architecture)
            || architecture != plan.Architecture)
            throw new InvalidDataException("The installed-runtime architecture does not match the exact prerequisite plan.");

        var runtimesElement = GetRequiredUniqueProperty(root, "runtimes");
        if (runtimesElement.ValueKind != JsonValueKind.Array || runtimesElement.GetArrayLength() is < 1 or > 128)
            throw new InvalidDataException("The installed-runtime list is invalid or too large.");
        var runtimes = new List<StoryInstalledRuntimeRecord>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in runtimesElement.EnumerateArray())
        {
            RequireExactProperties(item, "installed runtime", "name", "version", "architecture");
            var name = GetRequiredString(item, "name", 80);
            if (name is not ("Microsoft.NETCore.App" or "Microsoft.WindowsDesktop.App"))
                throw new InvalidDataException("The installed-runtime report contains an unsupported framework family.");
            var version = GetRequiredString(item, "version", 64);
            if (!RuntimeVersionPattern.IsMatch(version)) throw new InvalidDataException("An installed runtime version is outside the closed .NET 10 form.");
            var itemArchitectureText = GetRequiredString(item, "architecture", 16);
            if (!Enum.TryParse<StoryWindowsArchitecture>(itemArchitectureText, ignoreCase: false, out var itemArchitecture)
                || itemArchitecture != architecture)
                throw new InvalidDataException("An installed runtime has a foreign architecture.");
            if (!keys.Add(name + "\n" + version)) throw new InvalidDataException("The installed-runtime report contains a duplicate exact runtime.");
            runtimes.Add(new StoryInstalledRuntimeRecord(name, version, itemArchitecture));
        }
        runtimes.Sort((left, right) =>
        {
            var name = StringComparer.Ordinal.Compare(left.FrameworkName, right.FrameworkName);
            return name != 0 ? name : StringComparer.Ordinal.Compare(left.Version, right.Version);
        });
        var missing = plan.RequiredFrameworks
            .Where(required => !runtimes.Any(runtime => runtime.FrameworkName == required.Name && runtime.Version == required.Version))
            .Select(required => new StoryWindowsRuntimeFramework(required.Name, required.Version))
            .OrderBy(required => required.Name, StringComparer.Ordinal)
            .ToList().AsReadOnly();
        _ = VerifyCurrentRuntimePrerequisitePlan(plan);
        var evidence = new StoryInstalledRuntimeEvidence(path, recordedLength, Convert.ToHexString(SHA256.HashData(bytes)),
            observed, evaluatedUtc, collector, collectorSha, architecture, missing.Count == 0,
            runtimes.AsReadOnly(), missing);
        InstalledRuntimeEvidence.Add(evidence, new InstalledRuntimeAttestation(plan, path, evaluatedUtc));
        return evidence;
    }

    public static StoryInstalledRuntimeEvidence VerifyCurrentInstalledRuntimeEvidence(StoryInstalledRuntimeEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!InstalledRuntimeEvidence.TryGetValue(evidence, out var attestation))
            throw new InvalidOperationException("The installed-runtime evidence was not created by this process.");
        var current = InspectInstalledRuntimeEvidence(attestation.Plan, attestation.ReportPath, attestation.EvaluatedUtc);
        if (current.ReportPath != evidence.ReportPath || current.ReportSize != evidence.ReportSize || current.ReportSha256 != evidence.ReportSha256
            || current.ObservedUtc != evidence.ObservedUtc || current.EvaluatedUtc != evidence.EvaluatedUtc
            || current.CollectorName != evidence.CollectorName || current.CollectorSha256 != evidence.CollectorSha256
            || current.Architecture != evidence.Architecture || current.ExactRequirementsSatisfied != evidence.ExactRequirementsSatisfied
            || !current.Runtimes.SequenceEqual(evidence.Runtimes) || !current.MissingExactRequirements.SequenceEqual(evidence.MissingExactRequirements))
            throw new IOException("The installed-runtime evidence, report or prerequisite plan changed after inspection.");
        return current;
    }
}
