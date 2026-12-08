using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryScorm12ResumeOutputPlan(
    StoryScorm12ResumeIntegrationPlan IntegrationPlan,
    string RuntimeScriptPath,
    string LocationScriptPath,
    string BootstrapScriptPath,
    long BootstrapScriptSize,
    string BootstrapScriptSha256,
    IReadOnlyList<string> ScriptOrder,
    string ResumePolicy,
    StoryScorm12RuntimeBoundary Runtime);

public static partial class StoryScorm12Packaging
{
    private sealed record ResumeOutputAttestation(
        StoryScorm12ResumeIntegrationPlan IntegrationPlan,
        StoryScorm12BootstrapScript Bootstrap);
    private static readonly ConditionalWeakTable<StoryScorm12ResumeOutputPlan, ResumeOutputAttestation> ResumeOutputPlans = new();

    /// <summary>
    /// Plans the exact resume-enabled output document/resource replacement
    /// only. It writes, packages and executes nothing.
    /// </summary>
    public static StoryScorm12ResumeOutputPlan CreateResumeOutputPlan(
        StoryScorm12ResumeIntegrationPlan integrationPlan,
        StoryScorm12BootstrapScript resumeBootstrap)
    {
        ArgumentNullException.ThrowIfNull(integrationPlan);
        ArgumentNullException.ThrowIfNull(resumeBootstrap);
        if (!ResumeIntegrationPlans.TryGetValue(integrationPlan, out var integrationAttestation)
            || !ResumeBootstrapScripts.TryGetValue(resumeBootstrap, out var bootstrapAttestation)
            || !ReferenceEquals(bootstrapAttestation.Plan, integrationPlan)
            || !ReferenceEquals(integrationAttestation.BasePlan, integrationPlan.BasePlan)
            || !EqualVerification(StoryHtmlExportVerifier.Verify(integrationPlan.BasePlan.SourceDirectory), integrationAttestation.Verification))
            throw new InvalidOperationException("Use a current integration plan and its exact rendered resume bootstrap.");
        var bytes = resumeBootstrap.GetUtf8Bytes();
        if (resumeBootstrap.Utf8Size != bytes.LongLength
            || resumeBootstrap.Sha256 != Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)))
            throw new InvalidDataException("The resume bootstrap evidence changed before output planning.");
        var basePlan = integrationPlan.BasePlan;
        var order = new[] { basePlan.RuntimeScriptPath, integrationPlan.LocationScriptPath, basePlan.BootstrapScriptPath };
        if (order.Distinct(StringComparer.OrdinalIgnoreCase).Count() != order.Length
            || basePlan.SourceFiles.Any(file => order.Contains(file.RelativePath, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("The resume output script paths collide with each other or the static source.");
        var plan = new StoryScorm12ResumeOutputPlan(
            integrationPlan,
            basePlan.RuntimeScriptPath,
            integrationPlan.LocationScriptPath,
            basePlan.BootstrapScriptPath,
            resumeBootstrap.Utf8Size,
            resumeBootstrap.Sha256,
            Array.AsReadOnly(order),
            "static-slide-location-v1",
            integrationPlan.PlannedRuntime);
        ResumeOutputPlans.Add(plan, new ResumeOutputAttestation(integrationPlan, resumeBootstrap));
        return plan;
    }
}
