using System.Runtime.CompilerServices;

namespace TramaRamo.Core;

public sealed record StoryHtmlPlayerPlan(
    string SourceDirectory,
    string Title,
    int SlideCount,
    IReadOnlyList<StoryHtmlVerifiedFile> SourceFiles,
    string RuntimePath,
    long RuntimeSize,
    string RuntimeSha256,
    string PreviousControlId,
    string PreviousControlLabel,
    string NextControlId,
    string NextControlLabel,
    string PositionRegionId,
    int MaximumSlides,
    bool ProgressiveFallbackAllVisible,
    bool FocusDestinationHeading,
    bool UsesNetwork,
    string SourceClassification,
    string TargetClassification);

public static class StoryHtmlPlayerPackaging
{
    private sealed record PlanAttestation(StoryHtmlExportVerification Verification, StoryHtmlPlayerScript Runtime);
    private static readonly ConditionalWeakTable<StoryHtmlPlayerPlan, PlanAttestation> Plans = new();

    public static StoryHtmlPlayerPlan CreatePlan(string staticExportDirectory, StoryHtmlPlayerScript runtime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(staticExportDirectory);
        ArgumentNullException.ThrowIfNull(runtime);
        if (!StoryHtmlPlayerRuntime.IsAttested(runtime))
            throw new InvalidOperationException("Use the exact embedded accessible HTML player runtime.");
        var verified = StoryHtmlExportVerifier.Verify(staticExportDirectory);
        if (verified.SlideCount is < 1 or > 256)
            throw new InvalidDataException("The verified static export is outside the accessible player slide bound.");
        var files = verified.Files.OrderBy(file => file.RelativePath, StringComparer.Ordinal).ToList().AsReadOnly();
        if (files.Any(file => file.RelativePath == "storycanvas-player.js" || file.RelativePath == "player-policy.json"))
            throw new InvalidDataException("The verified static export collides with a reserved accessible-player path.");
        var plan = new StoryHtmlPlayerPlan(verified.Directory, verified.Title, verified.SlideCount, files,
            "storycanvas-player.js", runtime.Utf8Size, runtime.Sha256,
            "storycanvas-player-previous", "Previous slide", "storycanvas-player-next", "Next slide",
            "storycanvas-player-position", 256, true, true, false, "static-accessible-html-v1",
            "interactive-accessible-html-v1");
        Plans.Add(plan, new PlanAttestation(verified, runtime));
        return plan;
    }

    internal static bool TryGetAttestation(StoryHtmlPlayerPlan plan,
        out StoryHtmlExportVerification verification, out StoryHtmlPlayerScript runtime)
    {
        if (Plans.TryGetValue(plan, out var attestation))
        {
            verification = attestation.Verification; runtime = attestation.Runtime; return true;
        }
        verification = null!; runtime = null!; return false;
    }
}
